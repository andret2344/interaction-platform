<?php
declare(strict_types=1);

namespace YoursRemotely\Sharing;

use YoursRemotely\Delivery\{Catalog, Lifecycle};
use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Support\{CreationPage, Database, Fault, Input, Json, Secrets};

final readonly class OpenLinks
{
    // Member reads require neither credential digests nor PIN hashes.
    private const MEMBER_LINK = 'SELECT l.id, l.device_id, l.label, l.permissions, l.single_use,
        l.pin_hash IS NOT NULL pin_protected, l.enabled, l.used_at, l.revoked_at, l.created_at, l.expires_at,
        l.max_requests, l.max_concurrent, l.max_guests, q.max_uses, q.uses_count,
        (SELECT COUNT(*) FROM guests g WHERE g.link_id = l.id AND g.revoked_at IS NULL AND g.expires_at > ?) active_guests
        FROM open_links l LEFT JOIN open_link_usage q ON q.link_id = l.id WHERE l.owner_id = ?';

    public function __construct(
        private Database $db,
        private Auth $auth,
        private Catalog $catalog,
        private Lifecycle $life,
        private Limiter $limits,
        private string $origin
    ) {}

    private function present(array $row): array
    {
        $state = match (true) {
            (bool) $row['revoked_at'] => 'revoked',
            $row['expires_at'] !== null && $row['expires_at'] <= time() => 'expired',
            (bool) $row['used_at'] => 'used',
            !$row['enabled'] => 'disabled',
            default => 'active',
        };
        return [
            'id' => $row['id'], 'deviceId' => $row['device_id'], 'label' => $row['label'],
            'permissions' => Json::decode($row['permissions']), 'singleUse' => (bool) $row['single_use'],
            'pinProtected' => (bool) $row['pin_protected'], 'state' => $state,
            'createdAt' => $row['created_at'], 'expiresAt' => $row['expires_at'],
            'maxUses' => $row['max_uses'], 'uses' => $row['uses_count'] ?? 0,
            'maxRequests' => $row['max_requests'], 'maxConcurrent' => $row['max_concurrent'],
            'maxGuests' => $row['max_guests'], 'activeGuests' => $row['active_guests'] ?? 0,
        ];
    }

    /** @return 'current'|'all'|null */
    private static function view(Input $query): ?string
    {
        if (!$query->data) return null; // Preserve the original v1 summary for existing clients.
        if (($query->data['view'] ?? null) === 'all') {
            $query->only('view', 'before');
            return 'all';
        }
        $query->only('view')->enum('view', ['current']);
        return 'current';
    }

    public function list(Principal $actor, Input $query): array
    {
        $view = self::view($query);
        $revision = $this->life->safetyRevision($actor->owner);
        $now = time();
        [$before, $values] = CreationPage::boundary($query);
        $limit = CreationPage::SIZE + 1;
        // Current links include disabled links and used links with a remaining visit.
        [$suffix, $params] = match ($view) {
            'all' => [$before." ORDER BY created_at DESC, id DESC LIMIT $limit", $values],
            'current' => [' AND l.revoked_at IS NULL AND (l.expires_at IS NULL OR l.expires_at > ?)
                HAVING l.used_at IS NULL OR active_guests > 0 ORDER BY created_at DESC, id LIMIT 50', [$now]],
            null => [' ORDER BY (l.revoked_at IS NULL AND (l.expires_at IS NULL OR l.expires_at > ?) AND (l.used_at IS NULL OR active_guests > 0)) DESC,
                created_at DESC, id LIMIT 200', [$now]],
        };
        $rows = $this->db->all(self::MEMBER_LINK.$suffix, [$now, $actor->owner, ...$params]);
        $page = $view === 'all' ? ['next' => CreationPage::finish($rows)] : [];
        return ['safetyRevision' => $revision, 'links' => array_map($this->present(...), $rows)] + $page;
    }

    public function visits(Principal $actor, string $id, Input $query): array
    {
        $view = self::view($query);
        $this->owned($actor, $id);
        $now = time();
        [$before, $values] = CreationPage::boundary($query);
        $limit = CreationPage::SIZE + 1;
        $current = 'SELECT id, created_at, 1 active FROM guests WHERE link_id = ? AND revoked_at IS NULL AND expires_at > ?';
        // Pin every live visit on every page, even if it is older than the last ended visit.
        // Use one database snapshot so a concurrent withdrawal cannot duplicate or drop a visit.
        [$selection, $params] = match ($view) {
            'current' => [$current, [$id, $now]],
            'all' => ["$current UNION ALL (SELECT id, created_at, 0 active FROM guests WHERE link_id = ?
                AND (revoked_at IS NOT NULL OR expires_at <= ?)$before ORDER BY created_at DESC, id DESC LIMIT $limit)",
                [$id, $now, $id, $now, ...$values]],
            null => ['SELECT id, created_at, (revoked_at IS NULL AND expires_at > ?) active FROM guests
                WHERE link_id = ? ORDER BY active DESC, created_at DESC, id LIMIT 100', [$now, $id]],
        };
        $order = $view === null ? 'ASC' : 'DESC';
        $rows = $this->db->all(
            "SELECT g.id, g.created_at, g.expires_at, g.revoked_at, page.active,
             (SELECT COUNT(*) FROM interactions i WHERE i.guest_id = g.id) requestCount
             FROM ($selection) page JOIN guests g ON g.id = page.id
             ORDER BY page.active DESC, page.created_at DESC, page.id $order", $params
        );
        $pinned = count(array_filter(array_column($rows, 'active')));
        $page = $view === 'all' ? ['next' => CreationPage::finish($rows, $pinned)] : [];
        return ['visits' => array_map(static fn ($row) => [
            'id' => $row['id'], 'createdAt' => $row['created_at'], 'expiresAt' => $row['expires_at'],
            'revokedAt' => $row['revoked_at'], 'requestCount' => $row['requestCount'],
        ], $rows)] + $page;
    }

    private function owned(Principal $actor, string $id): array
    {
        return $this->db->one(self::MEMBER_LINK.' AND l.id = ?', [time(), $actor->owner, $id])
            ?? throw new Fault('not_found', 404);
    }

    /** Caller holds the owner lock. A native account can grant only to its own receiver. */
    private function checkTarget(Principal $actor, string $deviceId, array $permissions): void
    {
        $actor->authorizeTarget($deviceId);
        $device = $this->db->one(
            'SELECT d.permissions, u.rewards_enabled FROM devices d JOIN users u ON u.id = d.owner_id
             WHERE d.id = ? AND d.owner_id = ? AND d.expires_at > ?', [$deviceId, $actor->owner, time()]
        ) ?? throw new Fault('not_found', 404);
        $effective = $this->catalog->effective(Json::decode($device['permissions']), $permissions, (bool) $device['rewards_enabled']);
        Fault::require($permissions === $effective, 'permission_denied', 403);
    }

    /** Device credentials expire independently of a URL. Never follow a sign-in or a label automatically. */
    private function replaceExpiredTarget(Principal $actor, array $link, Input $input): void
    {
        $input->only('deviceId', 'previousDeviceId', 'delivery', 'safetyRevision', 'permissions');
        $input->enum('delivery', ['automatic']);
        $target = $input->id('deviceId');
        $previous = $input->id('previousDeviceId');
        $permissions = $this->catalog->permissions($input);
        $now = time();
        Fault::require(($link['expires_at'] === null || $link['expires_at'] > $now) && !$link['used_at'], 'link_expired', 410);
        $this->life->advanceSafety($actor->owner, $input->integer('safetyRevision', 0, PHP_INT_MAX));
        Fault::require($previous === $link['device_id'] && $permissions === Json::decode($link['permissions'])
            && $this->db->value('SELECT 1 FROM devices WHERE id = ? AND owner_id = ? AND expires_at <= ?',
                [$previous, $actor->owner, $now]), 'device_changed', 409);
        $this->checkTarget($actor, $target, $permissions);
        $this->life->endLink($link['id'], 'link_moved');
        $this->db->execute('UPDATE open_links SET device_id = ? WHERE id = ?', [$target, $link['id']]);
        $this->db->audit($actor->owner, 'link_moved', $link['id']);
    }

    public function create(Principal $actor, Input $input): array
    {
        $this->limits->take('link-create', $actor->owner, 20, 600);
        $input->only('label', 'deviceId', 'permissions', 'expiresIn', 'singleUse', 'pin', 'maxGuests', 'maxRequests', 'maxConcurrent', 'maxUses', 'delivery', 'safetyRevision');
        $input->enum('delivery', ['automatic']);
        $revision = $input->integer('safetyRevision', 0, PHP_INT_MAX);
        $label = $input->string('label', 1, 60);
        $deviceId = $input->id('deviceId');
        $actor->authorizeTarget($deviceId);
        $permissions = $this->catalog->permissions($input);
        $expires = LinkPolicy::expiry($input);
        $cap = LinkPolicy::uses($input);
        // Keep the conservative v1 default when no usage policy was supplied.
        $single = $input->flag('singleUse', !array_key_exists('maxUses', $input->data) || $cap === 1);
        Fault::require(!array_key_exists('maxUses', $input->data) || $single === ($cap === 1), field: 'maxUses');
        if ($single) $cap = 1;
        $requests = $input->integer('maxRequests', 1, 20, 5);
        $concurrent = $input->integer('maxConcurrent', 1, 3, 1);
        $guests = $input->integer('maxGuests', 1, 30, 5);
        $pinHash = array_key_exists('pin', $input->data) ? Secrets::password($input->pattern('pin', '/^[0-9]{4,10}$/D')) : null;
        return $this->db->transaction(function () use ($actor, $label, $deviceId, $permissions, $expires, $single, $requests, $concurrent, $guests, $pinHash, $cap, $revision) {
            $this->db->lockUsers($actor->owner);
            $this->auth->current($actor);
            $this->life->advanceSafety($actor->owner, $revision);
            $this->checkTarget($actor, $deviceId, $permissions);
            $count = $this->db->value(
                'SELECT COUNT(*) FROM open_links l WHERE l.owner_id = ? AND (l.expires_at IS NULL OR l.expires_at > ?) AND l.revoked_at IS NULL
                 AND (l.used_at IS NULL OR EXISTS (SELECT 1 FROM guests g WHERE g.link_id = l.id AND g.revoked_at IS NULL AND g.expires_at > ?))',
                [$actor->owner, time(), time()]
            );
            Fault::require($count < 50, 'link_limit', 409);
            $id = Secrets::id();
            $token = Secrets::token('l');
            $this->db->execute(
                'INSERT INTO open_links (id, owner_id, device_id, label, digest, pin_hash, permissions,
                 single_use, max_requests, max_concurrent, max_guests, created_at, expires_at) VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?)',
                [$id, $actor->owner, $deviceId, $label, Secrets::digest($token), $pinHash, Json::encode($permissions),
                 $single, $single ? 1 : $requests, $single ? 1 : $concurrent, $single ? 1 : $guests, time(), $expires]
            );
            $this->db->execute('INSERT INTO open_link_usage (link_id, max_uses) VALUES (?,?)', [$id, $cap]);
            $this->db->audit($actor->owner, 'link_created', $id);
            return ['link' => $this->present($this->owned($actor, $id)), 'url' => $this->origin.'/guest#'.$token];
        });
    }

    public function change(Principal $actor, string $id, ?Input $settings): array
    {
        return $this->db->transaction(function () use ($actor, $id, $settings) {
            $this->db->lockUsers($actor->owner);
            $this->auth->current($actor);
            $link = $this->owned($actor, $id);
            Fault::require(!$link['revoked_at'], 'link_revoked', 410);
            if ($settings === null) {
                $this->life->advanceSafety($actor->owner);
                $this->life->narrowLink($actor->owner, $id, []);
            } elseif (array_key_exists('deviceId', $settings->data)) {
                $this->replaceExpiredTarget($actor, $link, $settings);
            } elseif (array_key_exists('removePermissions', $settings->data)) {
                $removed = $this->catalog->kinds($settings->only('removePermissions'), 'removePermissions');
                Fault::require(($link['expires_at'] === null || $link['expires_at'] > time()) && !$link['used_at'], 'link_expired', 410);
                // Subtract from the current grant. A delayed editor cannot restore an earlier permission.
                $scope = Json::decode($link['permissions']);
                $remaining = $this->catalog->effective(array_diff($scope, $removed), $scope, true);
                if ($scope === $remaining) return $this->present($link);
                $this->life->advanceSafety($actor->owner);
                $this->life->narrowLink($actor->owner, $id, $remaining);
            } else {
                $enabled = $settings->flag('enabled');
                if ($enabled) $actor->authorizeTarget($link['device_id']);
                $settings->only('enabled', ...($enabled ? ['safetyRevision'] : []));
                $this->life->advanceSafety($actor->owner, $enabled ? $settings->integer('safetyRevision', 0, PHP_INT_MAX) : null);
                Fault::require(($link['expires_at'] === null || $link['expires_at'] > time()) && !$link['used_at'], 'link_expired', 410);
                $this->db->execute('UPDATE open_links SET enabled = ? WHERE id = ?', [$enabled, $id]);
                $event = $enabled ? 'link_enabled' : 'link_disabled';
                if (!$enabled) {
                    $this->life->endLink($id, $event);
                }
                $this->db->audit($actor->owner, $event, $id);
            }
            return $this->present($this->owned($actor, $id));
        });
    }

    private function checkAvailable(array $link): void
    {
        Fault::require(!$link['revoked_at'], 'link_revoked', 410);
        Fault::require($link['expires_at'] === null || $link['expires_at'] > time(), 'link_expired', 410);
        Fault::require(!$link['used_at'], 'link_used', 410);
        Fault::require($link['enabled'] && !$link['paused'] && !$link['links_suspended'], 'link_suspended', 403);
    }

    /** Checked under the owner's lock. Leaving frees a seat but never resets the visit budget. */
    private function checkVisitRate(string $link, int $now): void
    {
        $retry = 0;
        foreach ([60 => 30, 3600 => 180] as $seconds => $limit) {
            // Read only the boundary timestamp from the link_visit_page index, even for an old link.
            $boundary = $this->db->value(
                'SELECT created_at FROM guests WHERE link_id = ? AND created_at > ?
                 ORDER BY created_at DESC LIMIT 1 OFFSET ?', [$link, $now - $seconds, $limit - 1]
            );
            if ($boundary !== false) {
                $retry = max($retry, $boundary + $seconds - $now);
            }
        }
        if ($retry > 0) {
            throw new Fault('rate_limited', 429, retryAfter: $retry);
        }
    }

    public function exchange(Input $input, string $ip): array
    {
        $this->limits->take('exchange', $ip, 40);
        $input->only('token', 'pin');
        $token = $input->pattern('token', '/^l_[A-Za-z0-9_-]{43}$/D');
        $query = 'SELECT l.*, u.paused, u.links_suspended FROM open_links l
                  JOIN users u ON l.owner_id = u.id WHERE l.digest = ?';
        $args = [Secrets::digest($token)];
        $link = $this->db->one($query, $args) ?? throw new Fault('invalid_link', 404);
        $this->checkAvailable($link);
        if ($link['pin_hash'] !== null) {
            Fault::require(isset($input->data['pin']), 'pin_required', 401);
            $this->limits->take('pin-ip', $link['id'].$ip, 5, 300);
            $this->limits->take('pin-link', $link['id'], 30, 300);
            $pin = $input->pattern('pin', '/^[0-9]{4,10}$/D');
            Fault::require(password_verify($pin, $link['pin_hash']), 'invalid_pin', 401);
        }
        // Verify costly secrets before locking, then re-read the capability in the transaction.
        return $this->db->transaction(function () use ($link, $query, $args) {
            $this->db->lockUsers($link['owner_id']);
            $fresh = $this->db->one($query, $args) ?? throw new Fault('invalid_link', 404);
            $this->checkAvailable($fresh);
            $now = time();
            $count = $this->db->value(
                'SELECT COUNT(*) FROM guests WHERE link_id = ? AND expires_at > ? AND revoked_at IS NULL', [$link['id'], $now]
            );
            Fault::require($count < $fresh['max_guests'], 'guest_limit', 409);
            $this->checkVisitRate($link['id'], $now);
            $id = Secrets::id();
            $credential = Secrets::token('g');
            $expires = min($now + 1800, $fresh['expires_at'] ?? PHP_INT_MAX);
            $this->db->execute('INSERT INTO guests (id, link_id, digest, created_at, expires_at) VALUES (?,?,?,?,?)',
                [$id, $link['id'], Secrets::digest($credential), $now, $expires]);
            $this->db->audit($link['owner_id'], 'guest_joined', $link['id'], ['session' => $id]);
            return ['token' => $credential, 'sessionId' => $id, 'expiresAt' => $expires];
        });
    }

    public function endSession(Principal $actor, string $id): array
    {
        Fault::require(in_array($actor->kind, ['member','desktop'], true) || ($actor->kind === 'guest' && $actor->id === $id), 'not_found', 404);
        return $this->db->transaction(function () use ($actor, $id) {
            $this->db->lockUsers($actor->owner);
            $this->auth->current($actor);
            $link = $this->db->value(
                'SELECT g.link_id FROM guests g JOIN open_links l ON l.id = g.link_id WHERE g.id = ? AND l.owner_id = ?',
                [$id, $actor->owner]
            );
            Fault::require((bool) $link, 'not_found', 404);
            $reason = $actor->kind === 'guest' ? 'guest_left' : 'guest_removed';
            $changed = $this->db->execute('UPDATE guests SET revoked_at = ? WHERE id = ? AND revoked_at IS NULL', [time(), $id]);
            if ($changed) {
                $this->life->stop('guest_id = ?', [$id], $reason, false);
                $this->db->audit($actor->owner, $reason, $link, ['session' => $id]);
            }
            return ['id' => $id];
        });
    }
}
