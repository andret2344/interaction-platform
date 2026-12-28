<?php
declare(strict_types=1);

namespace YoursRemotely\Sharing;

use YoursRemotely\Delivery\{Catalog, Lifecycle};
use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Support\{Database, Fault, Input, Json, Secrets};

/** A friendship is symmetric. Each permission is directional, device-specific and replaceable. */
final readonly class Connections
{
    public function __construct(
        private Database $db,
        private Auth $auth,
        private Catalog $catalog,
        private Lifecycle $life,
        private Limiter $limits,
    ) {}

    private function peer(string $owner, Input $input): string
    {
        $handle = $input->only('handle')->pattern('handle', '/^[a-zA-Z0-9_]{3,32}$/D');
        $peer = $this->db->value('SELECT id FROM users WHERE handle = ?', [$handle]);
        Fault::require(is_string($peer) && $peer !== $owner, 'contact_unavailable', 404);
        return $peer;
    }

    private static function pair(string $owner, string $peer): array
    {
        return strcmp($owner, $peer) < 0 ? [$owner, $peer] : [$peer, $owner];
    }

    private function lock(Principal $actor, string $peer): void
    {
        $this->db->lockUsers($actor->owner, $peer);
        $this->auth->current($actor);
    }

    private function connection(string $id, string $owner): array
    {
        return $this->db->one(
            'SELECT *, IF(low_id = ?, high_id, low_id) peer FROM connections
             WHERE id = ? AND (low_id = ? OR high_id = ?)', [$owner, $id, $owner, $owner]
        ) ?? throw new Fault('not_found', 404);
    }

    private function blockExists(string $owner, string $peer): bool
    {
        return (bool) $this->db->value(
            'SELECT 1 FROM blocks WHERE (owner_id = ? AND blocked_id = ?) OR (owner_id = ? AND blocked_id = ?)',
            [$owner, $peer, $peer, $owner]
        );
    }

    /** Permission information is shown to the two parties only. No presence for pending invitations. */
    public function list(Principal $actor): array
    {
        $me = $actor->owner;
        $safetyRevision = $this->life->safetyRevision($me);
        $now = time();
        $rows = $this->db->all(
            'SELECT c.id, c.inviter_id, c.accepted_at, c.created_at, u.handle, u.display_name,
             (c.accepted_at IS NOT NULL AND EXISTS (SELECT 1 FROM devices d JOIN device_controls dc ON dc.device_id = d.id
                WHERE d.owner_id = u.id AND dc.availability <> \'offline\'
                AND d.live_until > ? AND d.expires_at > ?)) online
             FROM connections c JOIN users u ON u.id = IF(c.low_id = ?, c.high_id, c.low_id)
             WHERE c.low_id = ? OR c.high_id = ? ORDER BY c.created_at DESC, c.id',
            [$now, $now, $me, $me, $me]
        );
        $scopes = $this->db->all(
            'SELECT p.*, EXISTS(SELECT 1 FROM flow_permissions WHERE grant_id = p.id) allow_flows,
                d.permissions available, d.label, d.live_until, d.expires_at device_expires,
                u.paused, dc.availability, dc.stopped, u.rewards_enabled
             FROM permissions p JOIN devices d ON p.device_id = d.id AND p.owner_id = d.owner_id
             JOIN device_controls dc ON dc.device_id = d.id
             JOIN users u ON p.owner_id = u.id WHERE (p.owner_id = ? OR p.sender_id = ?) AND p.expires_at > ?
             ORDER BY d.label, p.id', [$me, $me, $now]
        );
        $grants = [];
        foreach ($scopes as $scope) {
            $expires = min($scope['expires_at'], $scope['device_expires']);
            if ($expires <= $now) continue;
            $allowed = $this->catalog->effective(Json::decode($scope['available']), Json::decode($scope['permissions']),
                (bool) $scope['rewards_enabled']);
            $grants[$scope['connection_id']][] = [
                'id' => $scope['id'], 'deviceId' => $scope['device_id'], 'label' => $scope['label'],
                'direction' => $scope['owner_id'] === $me ? 'receive' : 'send',
                'permissions' => Json::decode($scope['permissions']), 'allowed' => $allowed,
                'allowFlows' => (bool) $scope['allow_flows'],
                'available' => !$scope['paused'] && !$scope['stopped'] && $scope['live_until'] > $now &&
                    in_array($scope['availability'], ['online','away'], true),
                'availability' => $scope['live_until'] > $now ? $scope['availability'] : 'offline',
                'expiresAt' => $expires,
            ];
        }
        $connections = array_map(fn (array $row) => [
            'id' => $row['id'], 'handle' => $row['handle'], 'displayName' => $row['display_name'],
            'status' => $row['accepted_at'] ? 'friends' : ($row['inviter_id'] === $me ? 'sent' : 'received'),
            'online' => (bool) $row['online'], 'createdAt' => $row['created_at'],
            'grants' => $grants[$row['id']] ?? [],
        ], $rows);
        $blocked = $this->db->all(
            'SELECT u.id, u.handle FROM blocks b JOIN users u ON b.blocked_id = u.id WHERE b.owner_id = ? ORDER BY u.handle', [$me]
        );
        $groups = [];
        foreach ($this->db->all(
            'SELECT g.id, g.label, m.connection_id FROM circles g LEFT JOIN circle_members m ON m.circle_id = g.id
             WHERE g.owner_id = ? ORDER BY g.label, g.id, m.connection_id', [$me]
        ) as $row) {
            $groups[$row['id']] ??= ['id' => $row['id'], 'label' => $row['label'], 'connectionIds' => []];
            if ($row['connection_id']) $groups[$row['id']]['connectionIds'][] = $row['connection_id'];
        }
        return compact('connections', 'blocked', 'safetyRevision') + ['groups' => array_values($groups)];
    }

    /** Both users are locked. Link acceptance can complete a pending invitation in either direction. */
    public function befriend(string $owner, string $peer): bool
    {
        Fault::require($owner !== $peer && !$this->blockExists($owner, $peer), 'contact_unavailable', 404);
        $pair = self::pair($owner, $peer);
        $row = $this->db->one('SELECT id, accepted_at FROM connections WHERE low_id = ? AND high_id = ?', $pair);
        if ($row && $row['accepted_at']) return false;
        if ($row) {
            $id = $row['id'];
            $this->db->execute('UPDATE connections SET accepted_at = ? WHERE id = ?', [time(), $id]);
        } else {
            foreach ($pair as $user) {
                $count = $this->db->value('SELECT COUNT(*) FROM connections WHERE low_id = ? OR high_id = ?', [$user, $user]);
                Fault::require($count < 100, 'connection_limit', 409);
            }
            $id = Secrets::id();
            $this->db->execute('INSERT INTO connections (id, low_id, high_id, inviter_id, created_at, accepted_at)
                VALUES (?,?,?,?,?,?)', [$id, ...$pair, $owner, time(), time()]);
        }
        foreach ($pair as $user) $this->db->audit($user, 'invitation_accepted', $id);
        return true;
    }

    public function invite(Principal $actor, Input $input): array
    {
        $owner = $actor->owner;
        $this->limits->take('invite', $owner, 15, 600);
        $peer = $this->peer($owner, $input);
        return $this->db->transaction(function () use ($actor, $owner, $peer) {
            $this->lock($actor, $peer);
            Fault::require(!$this->blockExists($owner, $peer), 'contact_unavailable', 404);
            foreach ([$owner, $peer] as $user) {
                $count = $this->db->value('SELECT COUNT(*) FROM connections WHERE low_id = ? OR high_id = ?', [$user, $user]);
                Fault::require($count < 100, 'connection_limit', 409);
            }
            $pending = $this->db->value(
                'SELECT COUNT(*) FROM connections WHERE (low_id = ? OR high_id = ?) AND inviter_id <> ? AND accepted_at IS NULL',
                [$peer, $peer, $peer]
            );
            Fault::require($pending < 30, 'contact_unavailable', 404);
            $id = Secrets::id();
            $this->db->execute(
                'INSERT INTO connections (id, low_id, high_id, inviter_id, created_at) VALUES (?,?,?,?,?)',
                [$id, ...self::pair($owner, $peer), $owner, time()]
            );
            $this->db->audit($owner, 'invitation_sent', $id);
            $this->db->audit($peer, 'invitation_received', $id);
            return ['id' => $id];
        });
    }

    public function respond(Principal $actor, string $id, ?Input $input): array
    {
        $owner = $actor->owner;
        $peer = $this->connection($id, $owner)['peer'];
        return $this->db->transaction(function () use ($actor, $id, $input, $owner, $peer) {
            $this->lock($actor, $peer);
            $connection = $this->connection($id, $owner);
            $accept = false;
            if ($input !== null) {
                $accept = $input->only('accept')->flag('accept');
                Fault::require(!$connection['accepted_at'] && $connection['inviter_id'] !== $owner, 'forbidden', 403);
            }
            if ($accept) {
                Fault::require(!$this->blockExists($owner, $peer), 'contact_unavailable', 404);
                $this->db->execute('UPDATE connections SET accepted_at = ? WHERE id = ?', [time(), $id]);
                foreach ([$owner, $peer] as $user) $this->db->audit($user, 'invitation_accepted', $id);
            } else {
                $this->remove($id, $owner, $peer);
            }
            return ['id' => $id];
        });
    }

    /** Stop work in both directions before cascading permission and private group membership deletion. */
    private function remove(string $id, string $owner, string $peer): void
    {
        $this->life->stop('(owner_id = ? AND sender_id = ?) OR (owner_id = ? AND sender_id = ?)',
            [$owner, $peer, $peer, $owner], 'connection_ended');
        $this->db->execute('DELETE FROM connections WHERE id = ?', [$id]);
        foreach ([$owner, $peer] as $user) $this->db->audit($user, 'connection_ended', $id);
    }

    public function block(Principal $actor, Input $input): array
    {
        $owner = $actor->owner;
        $this->limits->take('block', $owner, 60);
        $peer = $this->peer($owner, $input);
        return $this->db->transaction(function () use ($actor, $owner, $peer) {
            $this->lock($actor, $peer);
            $this->blockLocked($owner, $peer);
            return ['id' => $peer];
        });
    }

    /** Caller holds both user locks and has revalidated the blocking account. */
    public function blockLocked(string $owner, string $peer): void
    {
        Fault::require($owner !== $peer, 'contact_unavailable', 404);
        if ($this->db->value('SELECT 1 FROM blocks WHERE owner_id = ? AND blocked_id = ?', [$owner, $peer])) return;
        $id = $this->db->value('SELECT id FROM connections WHERE low_id = ? AND high_id = ?', self::pair($owner, $peer));
        if ($id) $this->remove($id, $owner, $peer);
        // Group senders do not have to be friends. Unblocking must never revive their access.
        $pair = [$owner, $peer, $peer, $owner];
        $where = '(owner_id = ? AND sender_id = ?) OR (owner_id = ? AND sender_id = ?)';
        $this->life->stop($where, $pair, 'blocked');
        $this->db->execute("DELETE FROM group_grants WHERE $where", $pair);
        foreach ([$owner, $peer] as $user) $this->life->advanceSafety($user);
        $this->db->changed($peer);
        $this->db->execute('INSERT INTO blocks (owner_id, blocked_id, created_at) VALUES (?,?,?)', [$owner, $peer, time()]);
        $this->db->audit($owner, 'blocked', $peer);
    }

    public function unblock(Principal $actor, string $peer): array
    {
        return $this->db->transaction(function () use ($actor, $peer) {
            $this->lock($actor, $peer);
            $removed = $this->db->execute('DELETE FROM blocks WHERE owner_id = ? AND blocked_id = ?', [$actor->owner, $peer]);
            Fault::require($removed === 1, 'not_found', 404);
            $this->db->audit($actor->owner, 'unblocked', $peer);
            return ['id' => $peer];
        });
    }

    public function grant(Principal $actor, string $connectionId, Input $input): array
    {
        $owner = $actor->owner;
        $this->limits->take('grant', $owner, 40);
        $peer = $this->connection($connectionId, $owner)['peer'];
        $input->only('deviceId', 'permissions', 'expiresIn', 'allowFlows', 'safetyRevision', 'delivery');
        $input->enum('delivery', ['automatic']);
        $expected = $input->integer('safetyRevision', 0, PHP_INT_MAX);
        $flows = $input->flag('allowFlows', false);
        $deviceId = $input->id('deviceId');
        $actor->authorizeTarget($deviceId);
        $permissions = $this->catalog->permissions($input);
        $duration = $input->integer('expiresIn', 60, 30 * 86400);
        return $this->db->transaction(function () use ($actor, $connectionId, $owner, $peer, $deviceId, $permissions, $duration, $flows, $expected) {
            $this->lock($actor, $peer);
            Fault::require($this->connection($connectionId, $owner)['accepted_at'] && !$this->blockExists($owner, $peer),
                'permission_denied', 403);
            $device = $this->db->one(
                'SELECT d.permissions, d.expires_at, u.rewards_enabled FROM devices d JOIN users u ON d.owner_id = u.id
                 WHERE d.id = ? AND d.owner_id = ? AND d.expires_at > ?', [$deviceId, $owner, time()]
            ) ?? throw new Fault('not_found', 404);
            $available = $this->catalog->effective(Json::decode($device['permissions']), $permissions, (bool) $device['rewards_enabled']);
            Fault::require(!array_diff($permissions, $available), 'permission_denied', 403);
            $this->life->advanceSafety($owner, $expected);
            $old = $this->db->value('SELECT id FROM permissions WHERE connection_id = ? AND device_id = ?', [$connectionId, $deviceId]);
            if ($old) $this->withdraw($old, $owner, $peer);
            $id = Secrets::id();
            $expiresAt = min(time() + $duration, $device['expires_at']);
            $this->db->execute(
                'INSERT INTO permissions (id, connection_id, owner_id, sender_id, device_id, permissions, expires_at) VALUES (?,?,?,?,?,?,?)',
                [$id, $connectionId, $owner, $peer, $deviceId, Json::encode($permissions), $expiresAt]
            );
            if ($flows) $this->db->execute('INSERT INTO flow_permissions (grant_id) VALUES (?)', [$id]);
            $this->db->audit($owner, 'permission_given', $id);
            $this->db->audit($peer, 'permission_received', $id);
            return compact('id', 'expiresAt');
        });
    }

    public function revoke(Principal $actor, string $id): array
    {
        $query = 'SELECT owner_id, sender_id FROM permissions WHERE id = ? AND (owner_id = ? OR sender_id = ?)';
        $args = [$id, $actor->owner, $actor->owner];
        $candidate = $this->db->one($query, $args) ?? throw new Fault('not_found', 404);
        return $this->db->transaction(function () use ($actor, $id, $candidate, $query, $args) {
            $this->db->lockUsers($candidate['owner_id'], $candidate['sender_id']);
            $this->auth->current($actor);
            $grant = $this->db->one($query, $args) ?? throw new Fault('not_found', 404);
            $this->life->advanceSafety($grant['owner_id']);
            $this->withdraw($id, $grant['owner_id'], $grant['sender_id']);
            return ['id' => $id];
        });
    }

    private function withdraw(string $id, string $owner, string $peer): void
    {
        $this->life->stop('grant_id = ?', [$id], 'permission_revoked');
        $this->db->execute('DELETE FROM permissions WHERE id = ?', [$id]);
        foreach ([$owner, $peer] as $user) $this->db->audit($user, 'permission_revoked', $id);
    }
}
