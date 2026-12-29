<?php
declare(strict_types=1);

namespace YoursRemotely\Security;

use YoursRemotely\Support\{Fault, Secrets};
use Predis\Client;

final readonly class Limiter
{
    public function __construct(private Client $redis) {}

    /** One IPv6 subscriber controls at least a /64, so every address in it is the same source. */
    public static function source(string $ip): string
    {
        $bytes = filter_var($ip, FILTER_VALIDATE_IP) === false ? '' : (string) inet_pton($ip);
        if (strlen($bytes) !== 16) return $ip;
        // Dual-stack listeners can present IPv4 clients in mapped form. Never merge those.
        if (str_starts_with($bytes, str_repeat("\0", 10)."\xff\xff")) return (string) inet_ntop(substr($bytes, 12));
        return inet_ntop(substr($bytes, 0, 8).str_repeat("\0", 8)).'/64';
    }

    /** Rejected attempts from one source must not consume the shared target budget. */
    public function takeForTarget(string $bucket, string $target, string $ip, int $perPair, int $total, int $period): void
    {
        $this->take($bucket.'-pair', $target."\0".$ip, $perPair, $period);
        $this->take($bucket, $target, $total, $period);
    }

    /** Fixed-window counters with atomic expiry. Never put personal data in key names. */
    public function take(string $bucket, string $subject, int $limit, int $period = 60): void
    {
        $key = 'quota:'.$bucket.':'.Secrets::digest($subject);
        [$count, $ttl] = $this->redis->eval(
            "local n=redis.call('incr', KEYS[1]); if n==1 then redis.call('expire', KEYS[1], ARGV[1]) end; return {n,redis.call('ttl',KEYS[1])}",
            1, $key, (string) $period
        );
        if ($count > $limit) {
            throw new Fault('rate_limited', 429, retryAfter: max(1, (int) $ttl));
        }
    }
}
