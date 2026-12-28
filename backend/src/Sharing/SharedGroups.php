<?php
declare(strict_types=1);

namespace YoursRemotely\Sharing;

use YoursRemotely\Delivery\{Catalog, Lifecycle};
use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Support\{Database, Fault, Input, Json, Secrets};

/** A shared roster is separate from the private recipient lists used for batch sends. */
final readonly class SharedGroups
{
    public const MAX_MEMBERS = 10;
    private const MAX_GROUPS = 10;

    public function __construct(
        private Database $db,
        private Auth $auth,
        private Catalog $catalog,
        private Lifecycle $life,
        private Limiter $limits,
    ) {}

    private function capacity(string $owner): void
    {
        $count = $this->db->value('SELECT COUNT(*) FROM group_members WHERE user_id = ?', [$owner]);
        Fault::require($count < self::MAX_GROUPS, 'group_limit', 409);
    }

    public function create(Principal $actor, Input $input): array
    {
        $owner = $actor->owner;
        $this->limits->take('shared-group', $owner, 12, 600);
        $label = $input->only('label')->string('label', 1, 60);
        return $this->db->transaction(function () use ($actor, $owner, $label) {
            $this->db->lockUsers($owner);
            $this->auth->current($actor);
            $this->capacity($owner);
            $id = Secrets::id();
            $this->db->execute('INSERT INTO shared_groups (id, owner_id, label, created_at) VALUES (?,?,?,?)',
                [$id, $owner, $label, time()]);
            $this->db->execute("INSERT INTO group_members (id, group_id, user_id, role, joined_at) VALUES (?,?,?,'owner',?)",
                [Secrets::id(), $id, $owner, time()]);
            $this->db->audit($owner, 'group_created', $id);
            return ['id' => $id];
        });
    }

    public function list(Principal $actor): array
    {
        $me = $actor->owner;
        $revision = $this->life->safetyRevision($me);
        $rows = $this->db->all(
            'SELECT g.id, g.label, my.role my_role, m.id member_id, m.user_id, m.role, u.handle, u.display_name,
                EXISTS (SELECT 1 FROM blocks WHERE (owner_id = ? AND blocked_id = m.user_id)
                    OR (owner_id = m.user_id AND blocked_id = ?)) blocked
             FROM group_members my JOIN shared_groups g ON my.group_id = g.id
             JOIN group_members m ON m.group_id = g.id JOIN users u ON u.id = m.user_id
             WHERE my.user_id = ? ORDER BY g.label, g.id, m.role, u.handle', [$me, $me, $me]
        );
        $groups = [];
        foreach ($rows as $row) {
            $id = $row['id'];
            $groups[$id] ??= ['id'=>$id, 'label'=>$row['label'], 'role'=>$row['my_role'], 'members'=>[], 'grants'=>[]];
            $groups[$id]['members'][] = [
                'id'=>$row['member_id'], 'role'=>$row['role'], 'handle'=>$row['handle'], 'displayName'=>$row['display_name'],
                'self'=>$me === $row['user_id'], 'eligible'=>$me !== $row['user_id'] && !$row['blocked'],
            ];
        }
        $now = time();
        $grants = $this->db->all(
            'SELECT p.*, m.id member_id, d.label, d.permissions device_scope, d.live_until, d.expires_at device_expiry,
                u.paused, dc.availability, dc.stopped, u.rewards_enabled
             FROM group_grants p JOIN group_members m ON m.group_id = p.group_id
              AND m.user_id = IF(p.owner_id = ?, p.sender_id, p.owner_id)
             JOIN devices d ON d.id = p.device_id AND d.owner_id = p.owner_id JOIN device_controls dc ON dc.device_id = d.id JOIN users u ON u.id = p.owner_id
             WHERE (p.owner_id = ? OR p.sender_id = ?) AND p.expires_at > ? AND d.expires_at > ?
             ORDER BY d.label, p.id', [$me, $me, $me, $now, $now]
        );
        foreach ($grants as $row) {
            if (!isset($groups[$row['group_id']])) continue;
            $permissions = Json::decode($row['permissions']);
            $groups[$row['group_id']]['grants'][] = [
                'id'=>$row['id'], 'deviceId'=>$row['device_id'], 'label'=>$row['label'], 'memberId'=>$row['member_id'],
                'direction'=>$row['owner_id'] === $me ? 'receive' : 'send',
                'permissions'=>$permissions, 'allowed'=>$this->catalog->effective(Json::decode($row['device_scope']),
                    $permissions, (bool) $row['rewards_enabled']),
                'allowFlows'=>false, 'available'=>!$row['paused'] && !$row['stopped'] && $row['live_until'] > $now &&
                    in_array($row['availability'], ['online','away'], true),
                'availability' => $row['live_until'] > $now ? $row['availability'] : 'offline',
                'expiresAt'=>min($row['device_expiry'], $row['expires_at']),
            ];
        }
        return ['safetyRevision'=>$revision, 'groups'=>array_values($groups)];
    }

    /** Serialize all roster changes and their delivery effects in the same participant order. */
    public function lock(string $group, Principal $actor, bool $joining = false): array
    {
        $read = fn () => $this->db->all('SELECT id, user_id, role FROM group_members WHERE group_id = ? ORDER BY user_id', [$group]);
        $members = $read();
        $users = array_column($members, 'user_id');
        Fault::require($members && ($joining || in_array($actor->owner, $users, true)), 'not_found', 404);
        $this->db->lockUsers($actor->owner, ...$users);
        $this->auth->current($actor);
        Fault::require($read() === $members, 'group_changed', 409);
        return array_column($members, null, 'user_id');
    }

    /** Called with all participating accounts locked and an unexpired invitation. */
    public function join(Principal $actor, string $group, array $members): bool
    {
        $owner = $actor->owner;
        if (isset($members[$owner])) return false;
        $this->capacity($owner);
        Fault::require(count($members) < self::MAX_MEMBERS, 'group_full', 409);
        $blocked = $this->db->value(
            'SELECT 1 FROM group_members m JOIN blocks b ON (b.owner_id = ? AND b.blocked_id = m.user_id)
                OR (b.blocked_id = ? AND b.owner_id = m.user_id) WHERE m.group_id = ? LIMIT 1', [$owner, $owner, $group]);
        Fault::require(!$blocked, 'contact_unavailable', 404);
        $this->db->execute("INSERT INTO group_members (id, group_id, user_id, role, joined_at) VALUES (?,?,?,'member',?)",
            [Secrets::id(), $group, $owner, time()]);
        $this->db->audit($owner, 'group_joined', $group);
        foreach (array_keys($members) as $user) $this->db->audit($user, 'group_member_joined', $group);
        return true;
    }

    public function manage(Principal $actor, string $group, Input $input): array
    {
        $this->limits->take('group-manage', $actor->owner, 30);
        $input->only('memberId', 'action');
        $member = $input->id('memberId');
        $action = $input->enum('action', ['admin', 'member', 'remove']);
        return $this->db->transaction(function () use ($actor, $group, $member, $action) {
            $members = $this->lock($group, $actor);
            $target = array_column($members, null, 'id')[$member] ?? throw new Fault('not_found', 404);
            $self = $target['user_id'] === $actor->owner;
            $manager = $members[$actor->owner]['role'] === 'owner';
            Fault::require($target['role'] !== 'owner' && ($manager || ($self && $action === 'remove')), 'forbidden', 403);
            if ($action !== 'admin') {
                $this->db->execute('UPDATE invitation_links SET revoked_at = ? WHERE group_id = ? AND owner_id = ? AND revoked_at IS NULL',
                    [time(), $group, $target['user_id']]);
            }
            if ($action === 'remove') {
                $this->stopGrants($group, $target['user_id']);
                $this->db->execute('DELETE FROM group_members WHERE id = ?', [$member]);
            } else {
                $this->db->execute('UPDATE group_members SET role = ? WHERE id = ?', [$action, $member]);
            }
            foreach (array_keys($members) as $user) $this->db->audit($user, $action === 'remove' ? 'group_member_left' : 'group_role_changed', $group);
            return ['id'=>$group];
        });
    }

    /** Every sender is an explicit snapshot of a membership, including its non-reusable ID. */
    public function grant(Principal $actor, string $group, Input $input): array
    {
        $this->limits->take('grant', $actor->owner, 40);
        $input->only('memberIds', 'deviceId', 'permissions', 'expiresIn', 'safetyRevision', 'delivery');
        $input->enum('delivery', ['automatic']);
        $device = $input->id('deviceId');
        $actor->authorizeTarget($device);
        $selected = $input->strings('memberIds', 1, self::MAX_MEMBERS - 1, 32);
        foreach ($selected as $id) Fault::require(preg_match('/^[a-f0-9]{32}$/D', $id) === 1, field: 'memberIds');
        $types = $this->catalog->permissions($input);
        $duration = $input->integer('expiresIn', 60, 30 * 86400);
        $revision = $input->integer('safetyRevision', 0, PHP_INT_MAX);
        return $this->db->transaction(function () use ($actor, $group, $device, $selected, $types, $duration, $revision) {
            $members = array_column($this->lock($group, $actor), 'user_id', 'id');
            $owner = $actor->owner;
            $target = $this->db->one('SELECT d.permissions, d.expires_at, u.rewards_enabled FROM devices d
                JOIN users u ON d.owner_id = u.id WHERE d.id = ? AND d.owner_id = ? AND d.expires_at > ?',
                [$device, $owner, time()]) ?? throw new Fault('not_found', 404);
            $allowed = $this->catalog->effective(Json::decode($target['permissions']), $types, (bool) $target['rewards_enabled']);
            Fault::require(!array_diff($types, $allowed), 'permission_denied', 403);
            $this->life->advanceSafety($owner, $revision);
            $this->stopGrants($group, device: $device);
            $expires = min(time() + $duration, $target['expires_at']);
            foreach ($selected as $memberId) {
                $peer = $members[$memberId] ?? throw new Fault('group_changed', 409);
                Fault::require($peer !== $owner && !$this->db->value(
                    'SELECT 1 FROM blocks WHERE (owner_id = ? AND blocked_id = ?) OR (owner_id = ? AND blocked_id = ?)',
                    [$owner, $peer, $peer, $owner]), 'permission_denied', 403);
                $id = Secrets::id();
                $this->db->execute('INSERT INTO group_grants (id, group_id, owner_id, sender_id, device_id, permissions, expires_at)
                    VALUES (?,?,?,?,?,?,?)', [$id, $group, $owner, $peer, $device, Json::encode($types), $expires]);
                $this->db->audit($peer, 'group_permission_received', $id);
            }
            $this->db->audit($owner, 'group_permission_given', $group);
            return ['id'=>$group];
        });
    }

    public function revoke(Principal $actor, string $id): array
    {
        return $this->db->transaction(function () use ($actor, $id) {
            $group = $this->db->value('SELECT group_id FROM group_grants WHERE id = ? AND (owner_id = ? OR sender_id = ?)',
                [$id, $actor->owner, $actor->owner]);
            Fault::require(is_string($group), 'not_found', 404);
            $this->lock($group, $actor);
            $grant = $this->db->one('SELECT owner_id, sender_id FROM group_grants WHERE id = ?', [$id])
                ?? throw new Fault('not_found', 404);
            $this->life->advanceSafety($grant['owner_id']);
            $this->stopGrants($group, grant: $id);
            return ['id'=>$id];
        });
    }

    public function delete(Principal $actor, string $id): array
    {
        return $this->db->transaction(function () use ($actor, $id) {
            $members = $this->lock($id, $actor);
            Fault::require($members[$actor->owner]['role'] === 'owner', 'forbidden', 403);
            $this->stopGrants($id);
            $this->db->execute('DELETE FROM shared_groups WHERE id = ?', [$id]);
            foreach (array_keys($members) as $user) $this->db->audit($user, 'group_deleted', $id);
            return ['id'=>$id];
        });
    }

    /** Stop before foreign-key cascades erase the binding to the group. */
    public function stopGrants(string $group, ?string $participant = null, ?string $device = null, ?string $grant = null): void
    {
        $rows = $this->db->all('SELECT id, owner_id, sender_id FROM group_grants WHERE group_id = ?
            AND (? IS NULL OR owner_id = ? OR sender_id = ?) AND (? IS NULL OR device_id = ?) AND (? IS NULL OR id = ?) FOR UPDATE',
            [$group, $participant, $participant, $participant, $device, $device, $grant, $grant]);
        foreach ($rows as $row) {
            $id = $row['id'];
            $this->life->stop('grant_id = ?', [$id], 'permission_revoked');
            $this->db->execute('DELETE FROM group_grants WHERE id = ?', [$id]);
            $this->db->audit($row['owner_id'], 'group_permission_revoked', $id);
            $this->db->audit($row['sender_id'], 'group_permission_revoked', $id);
        }
    }
}
