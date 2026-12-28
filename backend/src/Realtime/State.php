<?php
declare(strict_types=1);

namespace YoursRemotely\Realtime;

use YoursRemotely\Delivery\{Access, History, Lifecycle};
use YoursRemotely\Security\{Auth, Principal};
use YoursRemotely\Support\{Database, Fault, Json, Secrets};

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
                'SELECT d.*, c.availability, u.paused OR c.stopped AS paused, u.links_suspended OR c.links_blocked AS links_suspended,
                    u.rewards_enabled, COALESCE(v.revision, 0) safety_revision
                 FROM devices d JOIN device_controls c ON c.device_id = d.id
                 JOIN users u ON u.id = d.owner_id LEFT JOIN safety_versions v ON v.owner_id = u.id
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
                'protocol' => Auth::DEVICE_PROTOCOL, 'deviceId' => $actor->id, 'label' => $device['label'], 'generation' => $generation, 'expiresAt' => $device['expires_at'],
                'availability' => $device['availability'], 'paused' => (bool) $device['paused'], 'linksSuspended' => (bool) $device['links_suspended'],
                'safetyRevision' => (int) $device['safety_revision'], 'permissions' => Json::decode($device['permissions']),
                'grants' => $this->access->rules($device), 'requests' => $requests,
            ];
        });
    }

    private function member(Principal $actor): array
    {
        $id = $actor->owner;
        $now = time();
        // Time alone can change the lists shown in Safety Center. Include only private
        // counts in the digest so a quiet account refreshes once at the expiry boundary.
        $user = $this->db->one(
            'SELECT paused, links_suspended, rewards_enabled, v.revision AS safety_revision, a.revision AS activity_revision,
                (SELECT COUNT(*) FROM sessions WHERE user_id = users.id AND expires_at > ?) AS active_sessions,
                (SELECT COUNT(*) FROM open_links l JOIN guests g ON g.link_id = l.id
                 WHERE l.owner_id = users.id AND l.revoked_at IS NULL AND (l.expires_at IS NULL OR l.expires_at > ?)
                   AND g.revoked_at IS NULL AND g.expires_at > ?) AS active_guests
             FROM users JOIN activity_versions a ON a.owner_id = users.id
             LEFT JOIN safety_versions v ON v.owner_id = users.id WHERE users.id = ?', [$now, $now, $now, $id]
        ) ?? throw new Fault('unauthorized', 401);
        $devices = $this->db->all(
            'SELECT id, availability, stopped, links_blocked, live_until > ? AND expires_at > ? AS online
             FROM devices d JOIN device_controls c ON c.device_id = d.id WHERE owner_id = ? ORDER BY id',
            [$now, $now, $id]
        );
        // Only accepted friends affect this opaque change signal. No device metadata leaves the service.
        $friends = $this->db->all(
            'SELECT c.id, u.display_name, u.paused, u.rewards_enabled, d.id device, d.live_until > ? online,
                p.id permission_id, IF(p.id IS NULL, NULL, d.permissions) allowed,
                IF(p.id IS NULL, NULL, d.label) label, dc.availability, dc.stopped
             FROM connections c JOIN users u ON u.id = IF(c.low_id = ?, c.high_id, c.low_id)
             LEFT JOIN devices d ON d.owner_id = u.id AND d.expires_at > ?
             LEFT JOIN device_controls dc ON dc.device_id = d.id
             LEFT JOIN permissions p ON p.connection_id = c.id AND p.device_id = d.id AND p.expires_at > ?
             WHERE c.accepted_at IS NOT NULL AND (c.low_id = ? OR c.high_id = ?) ORDER BY c.id, d.id',
            [$now, $id, $now, $now, $id, $id]
        );
        $groups = $this->db->all(
            'SELECT m.id, m.role, u.display_name, u.paused, g.id permission_id, g.permissions,
                d.label, d.live_until > ? online, u.rewards_enabled, dc.availability, dc.stopped
             FROM group_members me JOIN group_members m ON m.group_id = me.group_id JOIN users u ON u.id = m.user_id
             LEFT JOIN group_grants g ON g.group_id = m.group_id AND g.owner_id = m.user_id AND g.sender_id = me.user_id
                AND g.expires_at > ?
             LEFT JOIN devices d ON d.id = g.device_id AND d.expires_at > ?
             LEFT JOIN device_controls dc ON dc.device_id = d.id
             WHERE me.user_id = ? ORDER BY m.id, g.id', [$now, $now, $now, $id]);
        return [
            'paused' => (bool) $user['paused'], 'linksSuspended' => (bool) $user['links_suspended'],
            'safetyRevision' => (int) $user['safety_revision'],
            'revision' => Secrets::digest(Json::encode([$user, $devices, $friends, $groups])),
        ];
    }
}
