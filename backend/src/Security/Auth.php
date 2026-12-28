<?php
declare(strict_types=1);

namespace YoursRemotely\Security;

use YoursRemotely\Support\{Database, Fault, Json, Secrets};
use Predis\Client;

final readonly class Auth
{
    // Protocol 2 binds device sockets to grant-based delivery. Endpoints and the frame envelope stay v1.
    public const DEVICE_PROTOCOL = 2;
    public const COOKIE = 'yr_session';

    public function __construct(private Database $db, private Client $redis) {}

    public function identify(#[\SensitiveParameter] string $credential, bool $cookie = false): Principal
    {
        Fault::require((bool) preg_match('/^[wadgv]_[A-Za-z0-9_-]{43}$/D', $credential), 'unauthorized', 401);
        $kind = match ($credential[0]) {
            'w' => 'member',
            'd' => 'device',
            'a' => 'desktop',
            'g', 'v' => 'guest',
            default => throw new Fault('unauthorized', 401),
        };
        Fault::require($cookie === ($kind === 'member'), 'unauthorized', 401);
        if ($credential[0] === 'v') {
            $visit = $this->redis->get('handoff:visit:'.Secrets::digest($credential));
            Fault::require(is_string($visit), 'unauthorized', 401);
            return $this->lookup('guest', $visit, false);
        }
        return $this->lookup($kind, Secrets::digest($credential), true);
    }

    /** A second transport for an existing visit. It never renews the visit or consumes another seat. */
    public function guestAlias(string $visit): array
    {
        $guest = $this->lookup('guest', $visit, false);
        $ttl = $guest->expires - time();
        Fault::require($ttl > 0, 'link_expired', 410);
        $alias = Secrets::token('v');
        $this->redis->setex('handoff:visit:'.Secrets::digest($alias), $ttl, $guest->id);
        return ['kind'=>'guest', 'token'=>$alias, 'expiresAt'=>$guest->expires];
    }

    /** Recheck after acquiring the recipient lock, on ticket consumption and each live snapshot. */
    public function current(Principal $actor): Principal
    {
        return $this->lookup($actor->kind, $actor->id, false);
    }

    private function lookup(string $kind, string $value, bool $byDigest): Principal
    {
        $key = $byDigest ? 'digest' : 'id';
        $desktopKey = $byDigest ? 'a.digest' : 'd.id';
        $query = match ($kind) {
            'desktop' => "SELECT d.id, d.owner_id, d.expires_at FROM desktop_accounts a
                          JOIN devices d ON d.id = a.device_id WHERE $desktopKey = ? AND d.digest <> CONCAT('retired-', d.id)",
            'member' => "SELECT id, user_id owner_id, expires_at FROM sessions WHERE $key = ?",
            'device' => "SELECT id, owner_id, expires_at FROM devices WHERE $key = ? AND digest <> CONCAT('retired-', id)",
            'guest' => "SELECT g.id, l.owner_id, g.link_id, LEAST(g.expires_at,COALESCE(l.expires_at,g.expires_at)) expires_at,
                        g.revoked_at, l.revoked_at link_revoked, l.enabled, u.paused, u.links_suspended
                        FROM guests g JOIN open_links l ON g.link_id = l.id JOIN users u ON l.owner_id = u.id
                        WHERE g.$key = ?",
            default => throw new Fault('unauthorized', 401),
        };
        $row = $this->db->one($query, [$value]);
        if (!$row) {
            throw new Fault('unauthorized', 401);
        }
        if ($kind === 'guest') {
            Fault::require(!$row['revoked_at'] && !$row['link_revoked'], 'link_revoked', 410);
            Fault::require(!$row['paused'] && !$row['links_suspended'] && $row['enabled'], 'link_suspended', 403);
            Fault::require($row['expires_at'] > time(), 'link_expired', 410);
        }
        Fault::require($row['expires_at'] > time(), 'unauthorized', 401);
        return new Principal($kind, $row['id'], $row['owner_id'], $row['expires_at'], $row['link_id'] ?? null);
    }

    public function ticket(Principal $actor): array
    {
        $ticket = Secrets::token('t');
        $this->redis->setex('socket:v2:'.Secrets::digest($ticket), 15, Json::encode([$actor->kind, $actor->id]));
        return ['ticket' => $ticket, 'expiresIn' => 15, 'version' => 1];
    }

    public function redeem(#[\SensitiveParameter] string $ticket): Principal
    {
        Fault::require((bool) preg_match('/^t_[a-zA-Z0-9_-]{43}$/D', $ticket), 'bad_ticket', 401);
        $stored = $this->redis->eval("return redis.call('GETDEL',KEYS[1])", 1, 'socket:v2:'.Secrets::digest($ticket));
        Fault::require(is_string($stored), 'bad_ticket', 401);
        [$kind, $id] = Json::decode($stored);
        return $this->lookup($kind, $id, false);
    }
}
