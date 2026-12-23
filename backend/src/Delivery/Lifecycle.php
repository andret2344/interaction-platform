<?php
declare(strict_types=1);

namespace Interaction\Delivery;

use Interaction\Support\{Database, Fault, Json};

final readonly class Lifecycle
{
    private const SCRUB_RUN = "definition = JSON_OBJECT('label', JSON_UNQUOTE(JSON_EXTRACT(definition, '$.label'))), last_result = NULL, waiting_id = NULL";
    public const ACTIVE = "status IN ('requested','accepted','executing')";

    public function __construct(private Database $db) {}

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
        $this->record($row['id'], $next);
    }

    public function record(string $id, string $status): void
    {
        $this->db->execute('INSERT INTO transitions (interaction_id, status, occurred_at) VALUES (?, ?, ?)', [$id, $status, time()]);
    }

    /** The filter is fixed by the caller, never supplied by a client. */
    public function stop(string $where, array $params, string $reason, bool $includeRuns = true): void
    {
        $rows = $this->db->all('SELECT id, deadline, status FROM interactions WHERE '.self::ACTIVE." AND ($where) FOR UPDATE", $params);
        foreach ($rows as $row) {
            $this->transition($row, 'cancelled', $reason);
        }
        if ($includeRuns) {
            $this->db->execute(
                "UPDATE flow_runs SET status = 'cancelled', reason = ?, updated_at = ?, ".self::SCRUB_RUN." WHERE status = 'running' AND ($where)",
                [$reason, time(), ...$params]
            );
        }
    }

    public function stopRun(string $id, ?string $reason, string $status = 'cancelled'): void
    {
        $this->stop('run_id = ?', [$id], $reason ?? 'flow_ended', false);
        $this->db->execute(
            "UPDATE flow_runs SET status = ?, reason = ?, updated_at = ?, ".self::SCRUB_RUN." WHERE id = ? AND status = 'running'",
            [$status, $reason, time(), $id]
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
            'SELECT id, deadline, status FROM interactions WHERE owner_id = ? AND deadline <= ? AND '.self::ACTIVE.' FOR UPDATE',
            [$owner, $now]
        );
        foreach ($rows as $row) {
            $this->transition($row, 'expired', 'deadline');
        }
        $this->db->execute(
            "UPDATE flow_runs SET status = 'expired', reason = 'deadline', updated_at = ?, ".self::SCRUB_RUN."
             WHERE owner_id = ? AND status = 'running' AND expires_at <= ?", [$now, $owner, $now]
        );
    }

    public function disconnect(string $deviceId, string $generation): void
    {
        $this->db->transaction(function () use ($deviceId, $generation) {
            $device = $this->db->one('SELECT owner_id FROM devices WHERE id = ? AND generation = ?', [$deviceId, $generation]);
            if (!$device) {
                return;
            }
            $this->db->lockUsers($device['owner_id']);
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
