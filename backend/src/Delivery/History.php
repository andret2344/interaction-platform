<?php
declare(strict_types=1);

namespace Interaction\Delivery;

use Interaction\Security\Principal;
use Interaction\Support\{Database, Json};

final readonly class History
{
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
            'SELECT * FROM interactions WHERE guest_id = ? ORDER BY ('.Lifecycle::ACTIVE.') DESC, created_at DESC, id LIMIT 15', [$actor->id]
        );
        return array_map(self::summary(...), $rows);
    }

    public function activity(Principal $actor): array
    {
        $owner = $actor->owner;
        $rows = $this->db->all(
            'SELECT i.*, o.handle recipient, s.handle sender, l.label link_label FROM interactions i
             JOIN users o ON i.owner_id = o.id LEFT JOIN users s ON i.sender_id = s.id LEFT JOIN open_links l ON l.id = i.link_id
             WHERE i.owner_id = ? OR i.sender_id = ? ORDER BY ('.Lifecycle::ACTIVE.') DESC, i.created_at DESC, i.id LIMIT 100',
            [$owner, $owner]
        );
        $audit = $this->db->all(
            'SELECT event, subject_id subjectId, occurred_at occurredAt, context FROM audit WHERE owner_id = ? ORDER BY id DESC LIMIT 100', [$owner]
        );
        foreach ($audit as &$event) {
            $event['context'] = (object) Json::decode($event['context']);
        }
        $interactions = array_map(fn ($row) => self::summary($row) + [
            'direction' => $row['owner_id'] === $owner ? 'incoming' : 'outgoing',
            'peer' => $row['owner_id'] === $owner ? ($row['sender'] ?? $row['link_label']) : $row['recipient'],
            'linkId' => $row['link_id'], 'guestId' => $row['guest_id'], 'runId' => $row['run_id'],
        ], $rows);
        return compact('interactions', 'audit');
    }
}
