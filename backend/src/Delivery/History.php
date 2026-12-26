<?php
declare(strict_types=1);

namespace Interaction\Delivery;

use Interaction\Security\Principal;
use Interaction\Support\{Database, Fault, Json};

final readonly class History
{
    // History reads never load a configuration, device generation or idempotency key.
    private const SUMMARY = 'i.id, i.kind, i.randomized, i.status, i.created_at, i.updated_at, i.deadline, i.reason, i.result';
    private const MEMBER_FIELDS = self::SUMMARY.',
        i.owner_id, i.link_id, i.guest_id, i.run_id, o.handle recipient, s.handle sender, l.label link_label';
    private const PEOPLE = ' FROM interactions i JOIN users o ON i.owner_id = o.id
        LEFT JOIN users s ON i.sender_id = s.id LEFT JOIN open_links l ON l.id = i.link_id AND l.owner_id = i.owner_id';

    public function __construct(private Database $db) {}

    public static function summary(array $row): array
    {
        $result = $row['result'] !== null ? (object) Json::decode($row['result']) : null;
        // The resolver chose the concrete kind at submission. Never take that choice from the device.
        if ($result !== null && $row['randomized']) {
            $result->selected = $row['kind'];
        }
        return [
            'id' => $row['id'], 'kind' => $row['kind'], 'randomized' => (bool) $row['randomized'],
            'status' => $row['status'], 'createdAt' => $row['created_at'], 'updatedAt' => $row['updated_at'],
            'deadline' => $row['deadline'], 'reason' => $row['reason'],
            'result' => $result,
        ];
    }

    public function guest(Principal $actor): array
    {
        $rows = $this->db->all(
            'SELECT '.self::SUMMARY.' FROM interactions i WHERE guest_id = ? ORDER BY ('.Lifecycle::ACTIVE.') DESC, created_at DESC, id LIMIT 15', [$actor->id]
        );
        return array_map(self::summary(...), $rows);
    }

    private static function entry(array $row, string $owner): array
    {
        return self::summary($row) + [
            'direction' => $row['owner_id'] === $owner ? 'incoming' : 'outgoing',
            'peer' => $row['owner_id'] === $owner ? ($row['sender'] ?? $row['link_label']) : $row['recipient'],
            'linkId' => $row['link_id'], 'guestId' => $row['guest_id'], 'runId' => $row['run_id'],
        ];
    }

    public function detail(Principal $actor, string $id): array
    {
        // One consistent read even if a cancellation commits while the dialog opens.
        // Only the recipient can see their current device label or manage the visit.
        $rows = $this->db->all(
            'SELECT '.self::MEMBER_FIELDS.', i.duration, d.label device_label, g.expires_at visit_expires,
                t.status transition_status, t.occurred_at'.self::PEOPLE.'
             JOIN transitions t ON t.interaction_id = i.id
             LEFT JOIN devices d ON d.id = i.device_id AND d.owner_id = i.owner_id AND d.owner_id = ?
             LEFT JOIN guests g ON g.id = i.guest_id AND g.link_id = l.id AND l.owner_id = ?
                AND g.revoked_at IS NULL AND g.expires_at > ?
             WHERE i.id = ? AND (i.owner_id = ? OR i.sender_id = ?) ORDER BY t.id',
            [$actor->owner, $actor->owner, time(), $id, $actor->owner, $actor->owner]
        );
        $row = $rows[0] ?? throw new Fault('not_found', 404);
        return [
            'interaction' => self::entry($row, $actor->owner),
            'duration' => $row['duration'],
            'deviceLabel' => $row['device_label'],
            'visitExpiresAt' => $row['visit_expires'],
            'timeline' => array_map(static fn ($step) => [
                'status' => $step['transition_status'], 'occurredAt' => $step['occurred_at'],
            ], $rows),
        ];
    }

    public function activity(Principal $actor): array
    {
        $owner = $actor->owner;
        $rows = $this->db->all(
            'SELECT '.self::MEMBER_FIELDS.self::PEOPLE.'
             WHERE i.owner_id = ? OR i.sender_id = ? ORDER BY ('.Lifecycle::ACTIVE.') DESC, i.created_at DESC, i.id LIMIT 100',
            [$owner, $owner]
        );
        $audit = $this->db->all(
            'SELECT event, subject_id subjectId, occurred_at occurredAt, context FROM audit WHERE owner_id = ? ORDER BY id DESC LIMIT 100', [$owner]
        );
        foreach ($audit as &$event) {
            $event['context'] = (object) Json::decode($event['context']);
        }
        $interactions = array_map(static fn ($row) => self::entry($row, $owner), $rows);
        return compact('interactions', 'audit');
    }
}
