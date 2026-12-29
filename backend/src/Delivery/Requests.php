<?php
declare(strict_types=1);

namespace YoursRemotely\Delivery;

use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Sharing\Connections;
use YoursRemotely\Support\{Database, Fault, Input, Json, Secrets};

final readonly class Requests
{
    public function __construct(
        private Database $db,
        private Auth $auth,
        private Catalog $catalog,
        private Lifecycle $life,
        private Access $access,
        private Limiter $limits,
        private Connections $connections,
    ) {}

    public function send(Principal $actor, Input $input): array
    {
        $isGuest = $actor->kind === 'guest';
        if ($isGuest) {
            $input->only('requestId', 'kind', 'config', 'duration');
        } else {
            $input->only('requestId', 'kind', 'config', 'duration', 'grantId');
        }
        $this->limits->take('submit', $actor->id, 30);
        $grantId = $isGuest ? $actor->link : $input->id('grantId');
        $requestId = $input->id('requestId');
        $message = $this->catalog->validate($input);
        $target = $this->access->target($grantId, $isGuest);
        return $this->db->transaction(function () use ($actor, $isGuest, $grantId, $requestId, $target, $message) {
            $this->db->lockUsers($actor->owner, $target['owner_id']);
            $this->auth->current($actor);
            return $this->submit(
                $grantId, $isGuest ? $actor->id : null, $isGuest ? null : $actor->owner,
                $message, $requestId, source: $isGuest ? null : $actor
            );
        });
    }

    /** Caller holds all participant locks. All senders, including automation, go through this path. */
    public function submit(string $grantId, ?string $guestId, ?string $senderId, array $message, string $requestId,
                           ?string $runId = null, ?string $generation = null, ?int $runDeadline = null, ?Principal $source = null): array
    {
        $scope = $this->access->scope($grantId, $guestId, $senderId);
        if ($source) {
            $source->require('member', 'desktop');
            Fault::require($source->owner === $senderId && $source->expires > time(), 'unauthorized', 401);
            $scope['expires_at'] = min($scope['expires_at'], $source->expires);
        }
        if ($runId !== null) {
            Fault::require($runDeadline !== null && $runDeadline > time() && ($scope['allow_flows'] ?? false), 'permission_denied', 403);
            $scope['expires_at'] = min($scope['expires_at'], $runDeadline);
        }
        $owner = $scope['owner_id'];
        $device = $scope['device_id'];
        $now = time();
        $requestKey = Secrets::digest(($guestId ?? $senderId).':'.$requestId);
        Fault::require(!$this->db->value('SELECT 1 FROM interactions WHERE request_key = ?', [$requestKey]), 'duplicate_request', 409);
        Fault::require(!($scope['used_at'] ?? false), 'link_used', 410);
        Fault::require($scope['online'] && (!$generation || $generation === $scope['generation']), 'device_unavailable', 409);
        Fault::require(in_array($message['kind'], $scope['allowed'], true), 'permission_denied', 403);
        $this->life->expireFor($owner, $now);
        $this->checkLimits($scope, $guestId, $grantId, $senderId, $now);
        // Device-wide limits apply across members, guest visits and Flow runs under the same owner lock.
        if ($message['kind'] === 'open_tab') {
            $recent = $this->db->value("SELECT 1 FROM interactions WHERE device_id = ? AND kind = 'open_tab' AND created_at > ? LIMIT 1", [$device, $now - 60]);
            Fault::require(!$recent, 'rate_limited', 429);
        }
        if (in_array($message['kind'], ['image_overlay', 'keyboard_mess'], true)) {
            $current = $this->db->value('SELECT 1 FROM interactions WHERE device_id = ? AND kind = ? AND '.Lifecycle::ACTIVE.' LIMIT 1', [$device, $message['kind']]);
            Fault::require(!$current, 'busy', 409);
        }
        if ($guestId) {
            // Count admitted interactions, never previews, failed submissions or socket reconnections.
            $updated = $this->db->execute('UPDATE open_link_usage SET uses_count = uses_count + 1
                WHERE link_id = ? AND (max_uses IS NULL OR uses_count < max_uses)', [$grantId]);
            Fault::require($updated === 1, 'link_used', 410);
            if ($scope['max_uses'] !== null && $scope['uses_count'] + 1 >= $scope['max_uses']) {
                $this->db->execute('UPDATE open_links SET used_at = ? WHERE id = ?', [$now, $grantId]);
            }
        }
        $id = Secrets::id();
        $kind = $message['kind'];
        $deadline = min($scope['expires_at'], $now + 30);
        $this->db->execute(
            "INSERT INTO interactions (id, owner_id, device_id, generation, sender_id, guest_id, link_id, grant_id, run_id,
             request_key, kind, randomized, config, duration, status, deadline, authorized_until, created_at, updated_at)
             VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,'requested',?,?,?,?)",
            [$id, $owner, $device, $scope['generation'], $senderId, $guestId, $guestId ? $grantId : null, $grantId, $runId,
             $requestKey, $kind, false, Json::encode($message['config']), $message['duration'],
             $deadline, $scope['expires_at'], $now, $now]
        );
        if ($source) {
            $this->db->execute('INSERT INTO submission_origins (interaction_id, source_type, session_id) VALUES (?,?,?)',
                [$id, $source->kind, $source->id]);
        }
        $this->life->record($id, 'requested', $owner, $senderId);
        return History::summary($this->row($id));
    }

    private function checkLimits(array $scope, ?string $guestId, string $grantId, ?string $sender, int $now): void
    {
        $active = Lifecycle::ACTIVE;
        $owner = $scope['owner_id'];
        $count = $this->db->value("SELECT COUNT(*) FROM interactions WHERE owner_id = ? AND $active", [$owner]);
        Fault::require($count < 3, 'busy', 409);
        $recent = $this->db->value('SELECT COUNT(*) FROM interactions WHERE owner_id = ? AND created_at > ?', [$owner, $now - 60]);
        Fault::require($recent < 30, 'rate_limited', 429);
        if ($guestId) {
            $count = $this->db->value("SELECT COUNT(*) FROM interactions WHERE link_id = ? AND $active", [$grantId]);
            Fault::require($count < $scope['max_concurrent'], 'busy', 409);
            $requests = $this->db->value('SELECT COUNT(*) FROM interactions WHERE link_id = ? AND created_at > ?', [$grantId, $now - 60]);
            Fault::require($requests < $scope['max_requests'], 'rate_limited', 429);
        } else {
            $sending = $this->db->value("SELECT COUNT(*) FROM interactions WHERE sender_id = ? AND $active", [$sender]);
            Fault::require($sending < 12, 'busy', 409);
            $requests = $this->db->value('SELECT COUNT(*) FROM interactions WHERE sender_id = ? AND created_at > ?', [$sender, $now - 60]);
            Fault::require($requests < 20, 'rate_limited', 429);
        }
    }

    private function row(string $id): array
    {
        return $this->db->one('SELECT * FROM interactions WHERE id = ?', [$id]) ?? throw new Fault('not_found', 404);
    }

    private function lock(array $row): void
    {
        $this->db->lockUsers($row['owner_id'], $row['sender_id'] ?? $row['owner_id']);
    }

    /** Recipient-only, with no free text or copies of the interaction payload. */
    public function report(Principal $actor, string $id, Input $input): array
    {
        $this->limits->take('report', $actor->owner, 12, 600);
        $category = $input->only('category', 'protection')->enum('category', ['spam', 'harassment', 'unsafe', 'other']);
        $protection = $input->enum('protection', ['none', 'revoke_link', 'block_sender'], 'none');
        if ($protection === 'block_sender') $this->limits->take('block', $actor->owner, 60);
        $query = 'SELECT owner_id, sender_id, guest_id, link_id, run_id FROM interactions WHERE id = ? AND owner_id = ?';
        $candidate = $this->db->one($query, [$id, $actor->owner]) ?? throw new Fault('not_found', 404);
        return $this->db->transaction(function () use ($actor, $id, $category, $protection, $candidate, $query) {
            $this->lock($candidate);
            $this->auth->current($actor);
            $row = $this->db->one($query.' FOR UPDATE', [$id, $actor->owner]) ?? throw new Fault('not_found', 404);
            Fault::require($row === $candidate, 'not_found', 404);
            $guest = $row['guest_id'] !== null;
            Fault::require($protection === 'none' || $protection === ($guest ? 'revoke_link' : 'block_sender'), field: 'protection');
            if (!$this->db->value('SELECT 1 FROM interaction_reports WHERE interaction_id = ?', [$id])) {
                $this->db->execute('INSERT INTO interaction_reports
                    (interaction_id, category, reported_at, reporter_id, sender_id, link_id) VALUES (?,?,?,?,?,?)',
                    [$id, $category, time(), $actor->owner, $row['sender_id'], $row['link_id']]);
                $this->db->audit($actor->owner, 'interaction_reported', $id);
            }
            // A retry can add protection to an earlier report. Never accept a caller-supplied target.
            if ($protection === 'block_sender') {
                $this->connections->blockLocked($actor->owner, $row['sender_id']);
            } elseif ($protection === 'revoke_link') {
                $link = $this->db->one('SELECT owner_id, revoked_at FROM open_links WHERE id = ? FOR UPDATE', [$row['link_id']]);
                if ($link && !$link['revoked_at']) {
                    Fault::require($link['owner_id'] === $actor->owner, 'not_found', 404);
                    $this->life->advanceSafety($actor->owner);
                    $this->life->narrowLink($actor->owner, $row['link_id'], []);
                }
            } elseif ($guest) {
                $this->db->execute('UPDATE guests SET revoked_at = ? WHERE id = ? AND revoked_at IS NULL', [time(), $row['guest_id']]);
                $this->life->stop('guest_id = ?', [$row['guest_id']], 'guest_removed', false);
            } elseif ($row['run_id']) {
                $this->life->stopRun($row['run_id'], 'withdrawn');
            } else {
                $this->life->stop('id = ?', [$id], 'withdrawn', false);
            }
            return ['id'=>$id];
        });
    }

    public function cancel(Principal $actor, string $id): array
    {
        $candidate = $this->row($id);
        $canCancel = match ($actor->kind) {
            'guest' => $candidate['guest_id'] === $actor->id,
            'device' => $candidate['device_id'] === $actor->id,
            'member', 'desktop' => in_array($actor->owner, [$candidate['owner_id'], $candidate['sender_id']], true),
            default => false,
        };
        Fault::require($canCancel, 'not_found', 404);
        return $this->db->transaction(function () use ($actor, $candidate, $id) {
            $this->lock($candidate);
            $this->auth->current($actor);
            $row = $this->row($id);
            if (in_array($row['status'], ['requested', 'accepted', 'executing'], true)) {
                $this->life->transition($row, 'cancelled', 'withdrawn');
                if ($row['run_id']) {
                    $this->life->stopRun($row['run_id'], 'withdrawn');
                }
            }
            return History::summary($this->row($id));
        });
    }

    public function decision(Principal $device, string $id, Input $input): array
    {
        $action = $input->enum('action', ['claim', 'start', 'complete', 'reject', 'cancel']);
        $input->only('action', 'generation', ...($action === 'complete' ? ['result'] : []));
        $generation = $input->id('generation');
        $candidate = $this->row($id);
        Fault::require($candidate['device_id'] === $device->id, 'not_found', 404);
        return $this->db->transaction(function () use ($device, $candidate, $input, $action, $id, $generation) {
            $this->lock($candidate);
            $this->auth->current($device);
            $row = $this->row($id);
            Fault::require($row['generation'] === $generation, 'stale_connection', 409);
            $expected = match ($action) {
                'claim', 'reject' => ['requested'],
                'start' => ['accepted'],
                'complete' => ['executing'],
                'cancel' => ['requested', 'accepted', 'executing'],
                default => throw new Fault('invalid_input'),
            };
            Fault::require(in_array($row['status'], $expected, true), 'state_changed', 409);
            $this->access->validateRow($row);
            $until = $row['authorized_until'];
            match ($action) {
                'claim' => $this->life->transition($row, 'accepted', deadline: min($until, time() + 6)),
                // Three seconds of result-transport grace. The client stops at the actual duration.
                'start' => $this->life->transition($row, 'executing', deadline: min($until, time() + $row['duration'] + 3)),
                'reject' => $this->life->transition($row, 'rejected', 'local_policy'),
                'cancel' => $this->life->transition($row, 'cancelled', 'dismissed'),
                'complete' => $this->complete($row, $input->object('result')),
            };
            return History::summary($this->row($id));
        });
    }

    private function complete(array $row, Input $result): void
    {
        $config = Json::decode($row['config']);
        $validated = $this->catalog->result($row['kind'], $config, $result);
        $this->life->transition($row, 'completed', result: $validated);
    }
}
