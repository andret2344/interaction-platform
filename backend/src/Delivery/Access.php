<?php
declare(strict_types=1);

namespace YoursRemotely\Delivery;

use YoursRemotely\Security\Principal;
use YoursRemotely\Support\{Database, Fault, Json};

/** Resolve scoped access afresh. Link, connection and device lifetimes are independent. */
final readonly class Access
{
    public function __construct(private Database $db, private Catalog $catalog) {}

    public function target(string $grantId, bool $guest): array
    {
        $sql = $guest ? 'SELECT owner_id, device_id FROM open_links WHERE id = ?' :
            'SELECT owner_id, device_id FROM permissions WHERE id = ? UNION ALL
             SELECT owner_id, device_id FROM group_grants WHERE id = ?';
        return $this->db->one($sql, $guest ? [$grantId] : [$grantId, $grantId])
            ?? throw new Fault('permission_denied', 403);
    }

    /** Re-resolve the exact grant, including the authenticated guest session or sending member. */
    public function scope(string $id, ?string $guestId, ?string $senderId): array
    {
        $device = 'd.id device_id, d.owner_id, d.generation, d.live_until, d.permissions device_permissions,
                   d.expires_at device_expires, dc.availability, dc.stopped, dc.links_blocked, u.paused, u.links_suspended, u.rewards_enabled, u.locale';
        if ($guestId !== null) {
            $row = $this->db->one(
                "SELECT $device, l.permissions, LEAST(g.expires_at, COALESCE(l.expires_at, g.expires_at)) expires_at,
                  l.enabled, l.used_at, l.single_use, l.max_requests, l.max_concurrent, q.max_uses, q.uses_count
                 FROM open_links l JOIN guests g ON g.link_id = l.id
                 JOIN open_link_usage q ON q.link_id = l.id
                 JOIN devices d ON d.id = l.device_id AND d.owner_id = l.owner_id
                 JOIN device_controls dc ON dc.device_id = d.id
                 JOIN users u ON d.owner_id = u.id
                 WHERE l.id = ? AND g.id = ? AND l.revoked_at IS NULL AND g.revoked_at IS NULL",
                [$id, $guestId]
            ) ?? throw new Fault('link_revoked', 410);
            Fault::require($row['enabled'] && !$row['links_suspended'], 'link_suspended', 403);
        } else {
            $row = $this->db->one(
                "SELECT $device, p.permissions, p.expires_at, s.paused sender_paused,
                  EXISTS(SELECT 1 FROM flow_permissions WHERE grant_id = p.id) allow_flows
                 FROM permissions p JOIN connections c ON c.id = p.connection_id
                 JOIN devices d ON d.id = p.device_id AND d.owner_id = p.owner_id
                 JOIN device_controls dc ON dc.device_id = d.id
                 JOIN users u ON d.owner_id = u.id JOIN users s ON s.id = p.sender_id
                 WHERE p.id = ? AND p.sender_id = ? AND c.accepted_at IS NOT NULL
                 AND ((c.low_id = s.id AND c.high_id = u.id) OR (c.high_id = s.id AND c.low_id = u.id))
                 AND NOT EXISTS (SELECT 1 FROM blocks WHERE (owner_id = s.id AND blocked_id = u.id)
                    OR (owner_id = u.id AND blocked_id = s.id))",
                [$id, $senderId]
            ) ?? $this->db->one(
                "SELECT $device, p.permissions, p.expires_at, s.paused sender_paused, 0 allow_flows
                 FROM group_grants p JOIN devices d ON d.id = p.device_id AND d.owner_id = p.owner_id
                 JOIN device_controls dc ON dc.device_id = d.id
                 JOIN users u ON d.owner_id = u.id JOIN users s ON s.id = p.sender_id
                 JOIN group_members a ON a.group_id = p.group_id AND a.user_id = p.owner_id
                 JOIN group_members b ON b.group_id = p.group_id AND b.user_id = p.sender_id
                 WHERE p.id = ? AND p.sender_id = ? AND NOT EXISTS (SELECT 1 FROM blocks WHERE
                    (owner_id = s.id AND blocked_id = u.id) OR (owner_id = u.id AND blocked_id = s.id))",
                [$id, $senderId]
            ) ?? throw new Fault('permission_denied', 403);
            Fault::require(!$row['sender_paused'], 'paused', 403);
        }
        $now = time();
        Fault::require(!$row['paused'], 'paused', 403);
        Fault::require($row['expires_at'] > $now, 'permission_expired', 410);
        $row['expires_at'] = min($row['expires_at'], $row['device_expires']);
        $row['online'] = !$row['stopped'] && (!$guestId || !$row['links_blocked']) &&
            in_array($row['availability'], ['online', 'away'], true) &&
            $row['generation'] !== null && $row['live_until'] > $now && $row['device_expires'] > $now;
        $row['allowed'] = $this->catalog->effective(
            Json::decode($row['device_permissions']), Json::decode($row['permissions']), (bool) $row['rewards_enabled']
        );
        return $row;
    }

    public function validateRow(array $row): array
    {
        $scope = $this->scope($row['grant_id'], $row['guest_id'], $row['sender_id']);
        Fault::require(!$row['run_id'] || ($scope['allow_flows'] ?? false), 'permission_denied', 403);
        Fault::require($scope['online'] && $scope['device_id'] === $row['device_id'] &&
            $scope['generation'] === $row['generation'], 'device_unavailable', 409);
        Fault::require(in_array($row['kind'], $scope['allowed'], true)
            && (!$row['randomized'] || in_array('random', $scope['allowed'], true)), 'permission_denied', 403);
        Fault::require($row['authorized_until'] > time() && $row['deadline'] > time(), 'expired', 410);
        return $scope;
    }

    /** A separate policy list allows the receiver to reject an ungranted request even in a valid snapshot. */
    public function rules(array $device): array
    {
        if ($device['paused'] || !in_array($device['availability'], ['online', 'away'], true)) {
            return [];
        }
        $now = time();
        $rules = $this->db->all(
            "SELECT p.id, p.permissions, p.expires_at, 'member' source, s.handle sender,
                EXISTS(SELECT 1 FROM flow_permissions WHERE grant_id = p.id) allow_flows
             FROM permissions p JOIN connections c ON p.connection_id = c.id JOIN users s ON p.sender_id = s.id
             WHERE p.device_id = ? AND p.owner_id = ? AND p.expires_at > ? AND c.accepted_at IS NOT NULL AND s.paused = 0
             AND ((c.low_id = s.id AND c.high_id = p.owner_id) OR (c.high_id = s.id AND c.low_id = p.owner_id))
             AND NOT EXISTS (SELECT 1 FROM blocks WHERE (owner_id = s.id AND blocked_id = p.owner_id)
                 OR (owner_id = p.owner_id AND blocked_id = s.id))",
            [$device['id'], $device['owner_id'], $now]
        );
        $rules = array_merge($rules, $this->db->all(
            "SELECT p.id, p.permissions, p.expires_at, 'member' source, s.handle sender, 0 allow_flows
             FROM group_grants p JOIN users s ON s.id = p.sender_id
             JOIN group_members a ON a.group_id = p.group_id AND a.user_id = p.owner_id
             JOIN group_members b ON b.group_id = p.group_id AND b.user_id = p.sender_id
             WHERE p.device_id = ? AND p.owner_id = ? AND p.expires_at > ? AND s.paused = 0
             AND NOT EXISTS (SELECT 1 FROM blocks WHERE (owner_id = s.id AND blocked_id = p.owner_id)
                 OR (owner_id = p.owner_id AND blocked_id = s.id))", [$device['id'], $device['owner_id'], $now]
        ));
        if (!$device['links_suspended']) {
            $rules = array_merge($rules, $this->db->all(
                "SELECT id, permissions, expires_at, 'link' source, label sender FROM open_links
                 WHERE device_id = ? AND owner_id = ? AND (expires_at IS NULL OR expires_at > ?) AND enabled = 1 AND revoked_at IS NULL
                 AND (used_at IS NULL OR EXISTS (SELECT 1 FROM interactions WHERE link_id = open_links.id AND ".Lifecycle::ACTIVE.'))',
                [$device['id'], $device['owner_id'], $now]
            ));
        }
        return array_map(fn (array $row) => [
            'id' => $row['id'], 'source' => $row['source'], 'sender' => $row['sender'],
            'allowFlows' => (bool) ($row['allow_flows'] ?? false),
            'expiresAt' => min($row['expires_at'] ?? PHP_INT_MAX, $device['expires_at']),
            'permissions' => $this->catalog->effective(
                Json::decode($device['permissions']), Json::decode($row['permissions']), (bool) $device['rewards_enabled']
            ),
        ], $rules);
    }

    public function guestInfo(Principal $actor): array
    {
        $scope = $this->scope($actor->link, $actor->id, null);
        return [
            'sessionId' => $actor->id, 'permissions' => $scope['allowed'], 'online' => $scope['online'],
            // The visit stays readable while a receiver is offline. Submission still uses the shorter device deadline.
            'expiresAt' => $actor->expires, 'singleUse' => (bool) $scope['single_use'],
            'used' => $scope['used_at'] !== null, 'maxRequests' => $scope['max_requests'],
            'remainingUses' => $scope['max_uses'] === null ? null : max(0, $scope['max_uses'] - $scope['uses_count']),
            'maxConcurrent' => $scope['max_concurrent'],
        ];
    }
}
