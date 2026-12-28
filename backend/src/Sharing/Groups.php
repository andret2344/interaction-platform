<?php
declare(strict_types=1);

namespace YoursRemotely\Sharing;

use YoursRemotely\Delivery\{Catalog, Requests};
use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Support\{Database, Fault, Input, Secrets};

/** Private contact lists with atomic, bounded fan-out. A group never confers authority. */
final readonly class Groups
{
    private const SIZE = 5;

    public function __construct(
        private Database $db,
        private Auth $auth,
        private Catalog $catalog,
        private Requests $requests,
        private Limiter $limits,
    ) {}

    private function owned(Principal $actor, string $id): void
    {
        Fault::require((bool) $this->db->value('SELECT id FROM circles WHERE id = ? AND owner_id = ?', [$id, $actor->owner]),
            'not_found', 404);
    }

    private function identifiers(Input $input, string $key): array
    {
        $ids = $input->strings($key, 1, self::SIZE, 32);
        foreach ($ids as $id) {
            Fault::require(preg_match('/^[a-f0-9]{32}$/D', $id) === 1, field: $key);
        }
        return $ids;
    }

    public function save(Principal $actor, Input $input, ?string $edit = null): array
    {
        $this->limits->take('groups', $actor->owner, 30);
        $label = $input->only('label', 'connectionIds')->string('label', 1, 60);
        $ids = $this->identifiers($input, 'connectionIds');
        return $this->db->transaction(function () use ($actor, $edit, $ids, $label) {
            $owner = $actor->owner;
            $this->db->lockUsers($owner);
            $this->auth->current($actor);
            $id = $edit ?? Secrets::id();
            if ($edit) {
                $this->owned($actor, $id);
                $this->db->execute('UPDATE circles SET label = ? WHERE id = ?', [$label, $id]);
                $this->db->execute('DELETE FROM circle_members WHERE circle_id = ?', [$id]);
            } else {
                $count = $this->db->value('SELECT COUNT(*) FROM circles WHERE owner_id = ?', [$owner]);
                Fault::require($count < 30, 'group_limit', 409);
                $this->db->execute('INSERT INTO circles (id, owner_id, label) VALUES (?,?,?)', [$id, $owner, $label]);
            }
            foreach ($ids as $contact) {
                $valid = $this->db->value(
                    'SELECT id FROM connections WHERE id = ? AND accepted_at IS NOT NULL AND (low_id = ? OR high_id = ?)',
                    [$contact, $owner, $owner]
                );
                Fault::require((bool) $valid, 'permission_denied', 403);
                $this->db->execute('INSERT INTO circle_members (circle_id, connection_id) VALUES (?,?)', [$id, $contact]);
            }
            $this->db->audit($owner, 'group_saved', $id);
            return ['id' => $id];
        });
    }

    public function delete(Principal $actor, string $id): array
    {
        return $this->db->transaction(function () use ($actor, $id) {
            $this->db->lockUsers($actor->owner);
            $this->auth->current($actor);
            $this->owned($actor, $id);
            $this->db->execute('DELETE FROM circles WHERE id = ?', [$id]);
            $this->db->audit($actor->owner, 'group_deleted', $id);
            return ['id' => $id];
        });
    }

    /** Require exactly one current grant for each current friend. Never silently shrink a group. */
    private function recipients(Principal $actor, string $id, array $grants): array
    {
        $this->owned($actor, $id);
        $members = $this->db->all(
            'SELECT m.connection_id, IF(c.low_id = ?, c.high_id, c.low_id) recipient
             FROM circle_members m JOIN connections c ON c.id = m.connection_id WHERE m.circle_id = ?
             AND c.accepted_at IS NOT NULL AND (c.low_id = ? OR c.high_id = ?) ORDER BY m.connection_id',
            [$actor->owner, $id, $actor->owner, $actor->owner]
        );
        Fault::require(count($members) === count($grants), 'group_changed', 409);
        $result = [];
        foreach ($grants as $grant) {
            $row = $this->db->one('SELECT connection_id, owner_id FROM permissions WHERE id = ? AND sender_id = ?',
                [$grant, $actor->owner]) ?? throw new Fault('permission_denied', 403);
            Fault::require(!isset($result[$row['owner_id']]), 'permission_denied', 403);
            $result[$row['owner_id']] = ['grant' => $grant, 'connection' => $row['connection_id']];
        }
        foreach ($members as $member) {
            Fault::require(($result[$member['recipient']]['connection'] ?? '') === $member['connection_id'], 'permission_denied', 403);
        }
        return $result;
    }

    public function send(Principal $actor, string $id, Input $input): array
    {
        $this->limits->take('group-send', $actor->owner, 3);
        $input->only('grantIds', 'kind', 'config', 'duration', 'requestId');
        $grants = $this->identifiers($input, 'grantIds');
        $requestId = $input->id('requestId');
        $message = $this->catalog->validate($input);
        $targets = $this->recipients($actor, $id, $grants);
        return $this->db->transaction(function () use ($actor, $id, $message, $requestId, $grants, $targets) {
            $this->db->lockUsers($actor->owner, ...array_keys($targets));
            $this->auth->current($actor);
            Fault::require($targets === $this->recipients($actor, $id, $grants), 'group_changed', 409);
            $sent = [];
            foreach ($targets as $target) {
                // Use the caller's id once for batch replay protection, then fresh child IDs.
                $result = $this->requests->submit($target['grant'], null, $actor->owner, $message,
                    $sent ? Secrets::id() : $requestId, source: $actor);
                $sent[] = $result + ['connectionId' => $target['connection']];
            }
            $this->db->audit($actor->owner, 'group_sent', $id, ['size' => count($sent)]);
            return ['requests' => $sent];
        });
    }
}
