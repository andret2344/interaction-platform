<?php
declare(strict_types=1);

namespace YoursRemotely\Sharing;

use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Support\{Database, Fault, Input, Secrets};

final readonly class Invitations
{
    private const SELECT = 'SELECT l.*, u.handle, u.display_name, g.label group_label, m.role
        FROM invitation_links l JOIN users u ON u.id = l.owner_id LEFT JOIN shared_groups g ON g.id = l.group_id
        LEFT JOIN group_members m ON m.group_id = l.group_id AND m.user_id = l.owner_id ';
    private const ACTIVE = 'revoked_at IS NULL AND (expires_at IS NULL OR expires_at > ?)
        AND (max_uses IS NULL OR uses_count < max_uses)';

    public function __construct(
        private Database $db,
        private Auth $auth,
        private Limiter $limits,
        private Connections $contacts,
        private SharedGroups $groups,
        private string $origin,
    ) {}

    private function state(array $row): string
    {
        return match (true) {
            $row['revoked_at'] !== null || ($row['group_id'] && !in_array($row['role'], ['owner','admin'], true)) => 'revoked',
            $row['expires_at'] !== null && $row['expires_at'] <= time() => 'expired',
            $row['max_uses'] !== null && $row['uses_count'] >= $row['max_uses'] => 'used',
            default => 'active',
        };
    }

    private function describe(array $row): array
    {
        return [
            'kind'=>$row['kind'], 'label'=>$row['label'], 'group'=>$row['group_label'], 'handle'=>$row['handle'],
            'displayName'=>$row['display_name'], 'expiresAt'=>$row['expires_at'],
        ];
    }

    private function present(array $row): array
    {
        return $this->describe($row) + [
            'id'=>$row['id'], 'groupId'=>$row['group_id'], 'state'=>$this->state($row), 'uses'=>$row['uses_count'],
            'maxUses'=>$row['max_uses'], 'createdAt'=>$row['created_at'],
        ];
    }

    public function list(Principal $actor): array
    {
        $rows = $this->db->all(self::SELECT."
            WHERE l.owner_id = ? OR EXISTS (SELECT 1 FROM group_members a WHERE a.group_id = l.group_id
                 AND a.user_id = ? AND a.role IN ('owner','admin'))
            ORDER BY (".self::ACTIVE.') DESC, l.created_at DESC, l.id LIMIT 300', [$actor->owner, $actor->owner, time()]);
        return ['invitations'=>array_map($this->present(...), $rows)];
    }

    public function create(Principal $actor, Input $input): array
    {
        $owner = $actor->owner;
        $this->limits->take('invite-link', $owner, 20, 600);
        $kind = $input->enum('kind', ['friend','group']);
        $group = $kind === 'group' ? $input->id('groupId') : null;
        $input->only('kind', 'label', 'expiresIn', 'maxUses', ...($group ? ['groupId'] : []));
        $label = $input->string('label', 1, 60);
        $expires = LinkPolicy::expiry($input);
        $uses = LinkPolicy::uses($input);
        return $this->db->transaction(function () use ($actor, $owner, $kind, $label, $expires, $uses, $group) {
            $now = time();
            if ($group) {
                $members = $this->groups->lock($group, $actor);
                Fault::require($members[$owner]['role'] !== 'member', 'forbidden', 403);
                $count = $this->db->value('SELECT COUNT(*) FROM invitation_links WHERE group_id = ? AND '.self::ACTIVE, [$group, $now]);
                Fault::require($count < 20, 'link_limit', 409);
            } else {
                $this->db->lockUsers($owner);
                $this->auth->current($actor);
            }
            $count = $this->db->value('SELECT COUNT(*) FROM invitation_links WHERE owner_id = ? AND '.self::ACTIVE, [$owner, $now]);
            Fault::require($count < 50, 'link_limit', 409);
            $id = Secrets::id();
            $token = Secrets::token($kind === 'friend' ? 'f' : 'j');
            $this->db->execute('INSERT INTO invitation_links (id, kind, owner_id, group_id, label, digest, created_at, expires_at, max_uses)
                VALUES (?,?,?,?,?,?,?,?,?)', [$id, $kind, $owner, $group, $label, Secrets::digest($token), $now, $expires, $uses]);
            $this->db->audit($owner, 'invitation_link_created', $id);
            if ($group) $this->db->changed(...array_keys($members));
            $row = $this->db->one(self::SELECT.'WHERE l.id = ?', [$id]);
            return ['invitation'=>$this->present($row), 'url'=>$this->origin.'/invite#'.$token];
        });
    }

    private function lookup(Input $input): array
    {
        $token = $input->only('token')->pattern('token', '/^[fj]_[A-Za-z0-9_-]{43}$/D');
        return $this->active($this->db->one(self::SELECT.'WHERE l.digest = ?', [Secrets::digest($token)]));
    }

    private function active(?array $row): array
    {
        if ($row === null) throw new Fault('link_invalid', 404);
        $state = $this->state($row);
        Fault::require($state === 'active', 'link_'.$state, 410);
        return $row;
    }

    public function preview(Input $input, string $ip): array
    {
        $this->limits->take('invite-preview', $ip, 30);
        return $this->describe($this->lookup($input));
    }

    public function handoffReference(Input $input): array
    {
        $row = $this->lookup($input);
        return [$row['id'], $row['expires_at']];
    }

    private function byId(string $id): array
    {
        return $this->active($this->db->one(self::SELECT.'WHERE l.id = ?', [$id]));
    }

    public function handoffPreview(string $id): array
    {
        return $this->describe($this->byId($id));
    }

    private function limitJoins(Principal $actor, string $ip): void
    {
        $this->limits->take('invite-join-ip', $ip, 40, 600);
        $this->limits->take('invite-join', $actor->owner, 20, 600);
    }

    public function accept(Principal $actor, Input $input, string $ip): array
    {
        $this->limitJoins($actor, $ip);
        return $this->join($actor, $this->lookup($input));
    }

    public function acceptHandoff(Principal $actor, string $id, string $ip): array
    {
        $actor->require('desktop');
        $this->limitJoins($actor, $ip);
        return $this->join($actor, $this->byId($id));
    }

    private function join(Principal $actor, array $candidate): array
    {
        return $this->db->transaction(function () use ($actor, $candidate) {
            $owner = $candidate['owner_id'];
            $group = $candidate['group_id'];
            Fault::require($actor->owner !== $owner, 'own_invitation', 409);
            if ($group) {
                $members = $this->groups->lock($group, $actor, joining: true);
            } else {
                $this->db->lockUsers($owner, $actor->owner);
                $this->auth->current($actor);
            }
            $row = $this->byId($candidate['id']);
            $added = $group ? $this->groups->join($actor, $group, $members) : $this->contacts->befriend($owner, $actor->owner);
            if ($added) {
                $updated = $this->db->execute('UPDATE invitation_links SET uses_count = uses_count + 1 WHERE id = ? AND '.self::ACTIVE,
                    [$row['id'], time()]);
                Fault::require($updated === 1, 'link_used', 410);
                $this->db->audit($owner, 'invitation_link_used', $row['id']);
            }
            return ['kind'=>$row['kind'], 'joined'=>$added];
        });
    }

    public function revoke(Principal $actor, string $id): array
    {
        return $this->db->transaction(function () use ($actor, $id) {
            $row = $this->db->one('SELECT owner_id, group_id FROM invitation_links WHERE id = ?', [$id])
                ?? throw new Fault('not_found', 404);
            if ($row['group_id']) {
                $members = $this->groups->lock($row['group_id'], $actor);
                Fault::require($members[$actor->owner]['role'] !== 'member', 'forbidden', 403);
                $this->db->changed(...array_keys($members));
            } else {
                $this->db->lockUsers($actor->owner);
                $this->auth->current($actor);
                Fault::require($row['owner_id'] === $actor->owner, 'not_found', 404);
            }
            $this->db->execute('UPDATE invitation_links SET revoked_at = ? WHERE id = ? AND revoked_at IS NULL', [time(), $id]);
            $this->db->audit($actor->owner, 'invitation_link_revoked', $id);
            return ['id'=>$id];
        });
    }
}
