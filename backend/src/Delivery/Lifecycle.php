<?php
declare(strict_types=1);

namespace YoursRemotely\Delivery;

use YoursRemotely\Support\{Database, Fault, Json};

final readonly class Lifecycle
{
    private const SCRUB_RUN = "definition = JSON_OBJECT('label', JSON_UNQUOTE(JSON_EXTRACT(definition, '$.label'))), last_result = NULL, waiting_id = NULL";
    public const ACTIVE = "status IN ('requested','accepted','executing')";

    public function __construct(private Database $db) {}

    /** Read this before loading a form's data. An intervening write can only make the form stale. */
    public function safetyRevision(string $owner): int
    {
        return (int) $this->db->value('SELECT revision FROM safety_versions WHERE owner_id = ?', [$owner]);
    }

    /** Caller holds the recipient lock. Withdrawals always win over an earlier opt-in. */
    public function advanceSafety(string $owner, ?int $expected = null): int
    {
        $revision = $this->safetyRevision($owner);
        Fault::require($expected === null || $expected === $revision, 'safety_changed', 409);
        $this->db->execute('INSERT INTO safety_versions (owner_id, revision) VALUES (?, 1)
            ON DUPLICATE KEY UPDATE revision = revision + 1', [$owner]);
        return $revision + 1;
    }

    /** Caller holds the recipient lock. Terminal transitions scrub submitted content immediately. */
    public function transition(array $row, string $next, ?string $reason = null, ?array $result = null, ?int $deadline = null): void
    {
        $now = time();
        $final = !in_array($next, ['accepted', 'executing'], true);
        $count = $this->db->execute(
            'UPDATE interactions SET status = ?, updated_at = ?, reason = ?, result = ?, deadline = ?,
             config = IF(?, NULL, config) WHERE id = ? AND status = ?',
            [$next, $now, $reason, $result === null ? null : Json::encode((object) $result),
             $deadline ?? $row['deadline'], $final, $row['id'], $row['status']]
        );
        Fault::require($count === 1, 'state_changed', 409);
        if ($final && $row['sender_id'] !== null) {
            $this->db->execute('DELETE FROM submission_origins WHERE interaction_id = ?', [$row['id']]);
        }
        $this->record($row['id'], $next, $row['owner_id'], $row['sender_id']);
    }

    public function record(string $id, string $status, string $owner, ?string $sender): void
    {
        $this->db->changed($owner, $sender);
        $this->db->execute('INSERT INTO transitions (interaction_id, status, occurred_at) VALUES (?, ?, ?)', [$id, $status, time()]);
    }

    /** The filter is fixed by the caller, never supplied by a client. */
    public function stop(string $where, array $params, string $reason, bool $includeRuns = true): void
    {
        $rows = $this->db->all('SELECT id, deadline, status, owner_id, sender_id FROM interactions WHERE '.self::ACTIVE." AND ($where) FOR UPDATE", $params);
        foreach ($rows as $row) {
            $this->transition($row, 'cancelled', $reason);
        }
        if ($includeRuns) {
            $this->finishRuns($where, $params, $reason, 'cancelled');
        }
    }

    public function stopSender(string $kind, string $session): void
    {
        $this->stop('id IN (SELECT interaction_id FROM submission_origins WHERE source_type = ? AND session_id = ?)',
            [$kind, $session], 'session_revoked', false);
        if ($kind === 'member') {
            foreach ($this->db->all('SELECT run_id FROM flow_origins WHERE session_id = ?', [$session]) as $origin) {
                $this->stopRun($origin['run_id'], 'session_revoked');
            }
        }
    }

    /** All flows originate in a browser. Independent native submissions remain valid on password rotation. */
    public function stopBrowserWork(string $sender): void
    {
        $this->stop('sender_id = ? AND (run_id IS NOT NULL OR id IN
            (SELECT interaction_id FROM submission_origins WHERE source_type = ?))',
            [$sender, 'member'], 'session_revoked', false);
        $this->finishRuns('sender_id = ?', [$sender], 'session_revoked', 'cancelled');
    }

    public function stopRun(string $id, ?string $reason, string $status = 'cancelled'): void
    {
        $this->stop('run_id = ?', [$id], $reason ?? 'flow_ended', false);
        $this->finishRuns('id = ?', [$id], $reason, $status);
    }

    private function finishRuns(string $where, array $params, ?string $reason, string $status): void
    {
        $filter = "status = 'running' AND ($where)";
        $runs = $this->db->all("SELECT id, sender_id, owner_id FROM flow_runs WHERE $filter FOR UPDATE", $params);
        if (!$runs) return;
        foreach ($runs as $run) {
            $this->db->changed($run['sender_id'], $run['owner_id']);
            $this->db->execute('DELETE FROM flow_origins WHERE run_id = ?', [$run['id']]);
        }
        $this->db->execute(
            "UPDATE flow_runs SET status = ?, reason = ?, updated_at = ?, ".self::SCRUB_RUN." WHERE $filter",
            [$status, $reason, time(), ...$params]
        );
    }

    public function disableRewards(string $owner): void
    {
        $this->stop("owner_id = ? AND kind = 'points'", [$owner], 'rewards_disabled', false);
        $runs = $this->db->all(
            "SELECT id FROM flow_runs WHERE owner_id = ? AND status = 'running'
                AND JSON_CONTAINS(definition, JSON_QUOTE('points'), '$.required')", [$owner]
        );
        foreach ($runs as $run) $this->stopRun($run['id'], 'rewards_disabled');
    }

    /** Caller holds the owner lock and supplies a subset of the live scope. Empty means revoke. */
    public function narrowLink(string $owner, string $id, array $remaining): void
    {
        if (!$remaining) {
            $this->db->execute('UPDATE open_links SET revoked_at = ?, enabled = 0 WHERE id = ? AND owner_id = ?', [time(), $id, $owner]);
            $this->endLink($id, 'link_revoked');
            $this->db->audit($owner, 'link_revoked', $id);
            return;
        }
        $this->db->execute('UPDATE open_links SET permissions = ? WHERE id = ? AND owner_id = ?', [Json::encode($remaining), $id, $owner]);
        // A surprise needs both its concrete type and the separate random permission.
        $marks = implode(',', array_fill(0, count($remaining), '?'));
        $this->stop("link_id = ? AND (kind NOT IN ($marks) OR (randomized = 1 AND ? = 0))",
            [$id, ...$remaining, in_array('random', $remaining, true)], 'link_narrowed', false);
        $this->db->audit($owner, 'link_narrowed', $id);
    }

    public function endLink(string $linkId, string $reason): void
    {
        $this->db->execute('UPDATE guests SET revoked_at = ? WHERE link_id = ? AND revoked_at IS NULL', [time(), $linkId]);
        $this->stop('link_id = ?', [$linkId], $reason, false);
    }

    public function endLinks(string $owner, string $reason): void
    {
        $this->db->execute(
            'UPDATE guests g JOIN open_links l ON l.id = g.link_id SET g.revoked_at = ? WHERE l.owner_id = ? AND g.revoked_at IS NULL',
            [time(), $owner]
        );
        $this->stop('owner_id = ? AND link_id IS NOT NULL', [$owner], $reason, false);
    }

    public function expireFor(string $owner, int $now): void
    {
        $rows = $this->db->all(
            'SELECT id, deadline, status, owner_id, sender_id FROM interactions WHERE owner_id = ? AND deadline <= ? AND '.self::ACTIVE.' FOR UPDATE',
            [$owner, $now]
        );
        foreach ($rows as $row) {
            $this->transition($row, 'expired', 'deadline');
        }
        $this->finishRuns('owner_id = ? AND expires_at <= ?', [$owner, $now], 'deadline', 'expired');
    }

    public function disconnect(string $deviceId, string $generation): void
    {
        $this->db->transaction(function () use ($deviceId, $generation) {
            $device = $this->db->one('SELECT owner_id FROM devices WHERE id = ? AND generation = ?', [$deviceId, $generation]);
            if (!$device) {
                return;
            }
            $this->db->lockUsers($device['owner_id']);
            $this->db->changed($device['owner_id']);
            $this->db->execute('UPDATE devices SET generation = NULL, live_until = 0 WHERE id = ? AND generation = ?', [$deviceId, $generation]);
            $this->stop('device_id = ? AND generation = ?', [$deviceId, $generation], 'disconnected');
        });
    }

    public function retireConnections(): void
    {
        $devices = $this->db->all('SELECT id, generation FROM devices WHERE generation IS NOT NULL');
        foreach ($devices as $device) $this->disconnect($device['id'], $device['generation']);
    }

    public function sweep(): void
    {
        $now = time();
        $stale = $this->db->all('SELECT id, generation FROM devices WHERE generation IS NOT NULL AND live_until > 0 AND live_until <= ? LIMIT 100', [$now]);
        foreach ($stale as $row) {
            $this->disconnect($row['id'], $row['generation']);
        }
        $owners = $this->db->all('SELECT DISTINCT owner_id FROM interactions WHERE deadline <= ? AND '.self::ACTIVE.' LIMIT 100', [$now]);
        foreach ($owners as $row) {
            $this->db->transaction(function () use ($row, $now) {
                $this->db->lockUsers($row['owner_id']);
                $this->expireFor($row['owner_id'], $now);
            });
        }
    }
}
