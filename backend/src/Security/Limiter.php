<?php
declare(strict_types=1);

namespace YoursRemotely\Security;

use YoursRemotely\Support\{Fault, Secrets};
use Predis\Client;

final readonly class Limiter
{
    public function __construct(private Client $redis) {}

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
