<?php
declare(strict_types=1);

namespace Interaction\Realtime;

use Interaction\Delivery\{Access, History, Lifecycle};
use Interaction\Security\{Auth, Principal};
use Interaction\Support\{Database, Fault, Json, Secrets};

final readonly class State
{
    private const LEASE = 7;

    public function __construct(
        private Database $db,
        private Auth $auth,
        private Access $access,
        private History $history,
        private Lifecycle $life
    ) {}

    public function connect(Principal $actor): string
    {
        $generation = Secrets::id();
        if ($actor->kind === 'device') {
            $this->db->transaction(function () use ($actor, $generation) {
                $this->db->lockUsers($actor->owner);
                $this->auth->current($actor);
                $this->life->stop('device_id = ?', [$actor->id], 'reconnected');
                // Presence starts only after the client acknowledges the first policy snapshot.
                $this->db->execute(
                    'UPDATE devices SET generation = ?, live_until = 0 WHERE id = ?', [$generation, $actor->id]
                );
            });
        }
        return $generation;
    }

    public function acknowledge(Principal $actor, string $generation): void
    {
        if ($actor->kind !== 'device') {
            return;
        }
        $now = time();
        $this->db->execute(
            'UPDATE devices SET live_until = ?, last_seen = ? WHERE id = ? AND generation = ? AND expires_at > ?
             AND (live_until = 0 OR live_until > ?)', [$now + self::LEASE, $now, $actor->id, $generation, $now, $now]
        );
    }

    public function snapshot(Principal $actor, string $generation): array
    {
        $this->auth->current($actor);
        $data = match ($actor->kind) {
            'device' => $this->desktop($actor, $generation),
            'member' => $this->member($actor),
            'guest' => $this->access->guestInfo($actor) + ['requests' => $this->history->guest($actor)],
            default => throw new Fault('unauthorized', 401),
        };
        return ['role' => $actor->kind] + $data;
    }

    private function desktop(Principal $actor, string $generation): array
    {
        return $this->db->transaction(function () use ($actor, $generation) {
            $this->db->lockUsers($actor->owner);
            $device = $this->db->one(
                'SELECT d.*, u.paused, u.links_suspended, u.rewards_enabled, COALESCE(v.revision, 0) safety_revision
                 FROM devices d JOIN users u ON u.id = d.owner_id LEFT JOIN safety_versions v ON v.owner_id = u.id
                 WHERE d.id = ? AND d.generation = ? AND d.expires_at > ?',
                [$actor->id, $generation, time()]
            ) ?? throw new Fault('stale_connection', 409);
            Fault::require($device['live_until'] === 0 || $device['live_until'] > time(), 'stale_connection', 409);
            $pending = $this->db->all(
                'SELECT * FROM interactions WHERE device_id = ? AND generation = ? AND '.Lifecycle::ACTIVE.' ORDER BY created_at, id LIMIT 3',
                [$actor->id, $generation]
            );
            $requests = [];
            foreach ($pending as $row) {
                try {
                    $this->access->validateRow($row);
                } catch (Fault $error) {
                    $this->life->transition($row, $error->status === 410 ? 'expired' : 'cancelled', $error->error);
                    continue;
                }
                $requests[] = History::summary($row) + [
                    'grantId' => $row['grant_id'], 'runId' => $row['run_id'], 'generation' => $row['generation'],
                    'source' => $row['guest_id'] ? 'link' : 'member', 'config' => Json::decode($row['config']),
                    'duration' => $row['duration'], 'authorizedUntil' => $row['authorized_until'],
                ];
            }
            return [
                'deviceId' => $actor->id, 'label' => $device['label'], 'generation' => $generation, 'expiresAt' => $device['expires_at'],
                'paused' => (bool) $device['paused'], 'linksSuspended' => (bool) $device['links_suspended'],
                'safetyRevision' => (int) $device['safety_revision'], 'permissions' => Json::decode($device['permissions']),
                'grants' => $this->access->rules($device), 'requests' => $requests,
            ];
        });
    }

    private function member(Principal $actor): array
    {
        $id = $actor->owner;
        $now = time();
        $user = $this->db->one(
            'SELECT paused, links_suspended, rewards_enabled, COALESCE(v.revision,0) safety_revision
             FROM users LEFT JOIN safety_versions v ON v.owner_id = users.id WHERE users.id = ?', [$id]
        ) ?? throw new Fault('unauthorized', 401);
        $devices = $this->db->all(
            'SELECT id, live_until > ? AS online FROM devices WHERE owner_id = ? ORDER BY id', [$now, $id]
        );
        // Only accepted friends affect this opaque change signal. No device metadata leaves the service.
        $friends = $this->db->all(
            'SELECT c.id, u.display_name, u.paused, u.rewards_enabled, d.id device, d.live_until > ? online,
                p.id permission_id, IF(p.id IS NULL, NULL, d.permissions) allowed,
                IF(p.id IS NULL, NULL, d.label) label
             FROM connections c JOIN users u ON u.id = IF(c.low_id = ?, c.high_id, c.low_id)
             LEFT JOIN devices d ON d.owner_id = u.id AND d.expires_at > ?
             LEFT JOIN permissions p ON p.connection_id = c.id AND p.device_id = d.id AND p.expires_at > ?
             WHERE c.accepted_at IS NOT NULL AND (c.low_id = ? OR c.high_id = ?) ORDER BY c.id, d.id',
            [$now, $id, $now, $now, $id, $id]
        );
        $revision = $this->db->one(
            'SELECT (SELECT MAX(id) FROM audit WHERE owner_id = ?) AS audit_id,
             (SELECT MAX(t.id) FROM transitions t JOIN interactions i ON i.id = t.interaction_id
              WHERE i.owner_id = ? OR i.sender_id = ?) AS transition_id,
             (SELECT MAX(id) FROM ledger WHERE owner_id = ?) AS ledger_id,
             (SELECT COUNT(*) FROM flow_runs WHERE (sender_id = ? OR owner_id = ?) AND status = "running") AS runs,
             (SELECT MAX(e.id) FROM flow_events e JOIN flow_runs r ON r.id = e.run_id
                WHERE r.sender_id = ? OR r.owner_id = ?) AS event_id',
            [$id, $id, $id, $id, $id, $id, $id, $id]
        );
        return [
            'paused' => (bool) $user['paused'], 'linksSuspended' => (bool) $user['links_suspended'],
            'safetyRevision' => (int) $user['safety_revision'],
            'revision' => Secrets::digest(Json::encode([$user, $devices, $friends, $revision])),
        ];
    }
}
