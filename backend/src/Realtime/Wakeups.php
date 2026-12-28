<?php
declare(strict_types=1);

namespace YoursRemotely\Realtime;

use YoursRemotely\Support\Secrets;
use Predis\Client;

/**
 * Coalesced change notices for one worker. These hints never convey permissions or content.
 * Messages can disappear without affecting authority, expiry or periodic reconciliation.
 */
final readonly class Wakeups
{
    private const KEY = 'live:changed';

    public function __construct(private Client $redis) {}

    /** @param list<string> $owners */
    public function publish(array $owners): void
    {
        if (!$owners) return;
        $this->redis->eval(<<<'LUA'
            if redis.call('scard', KEYS[1]) + #ARGV <= 1024 then
                redis.call('sadd', KEYS[1], unpack(ARGV))
                redis.call('expire', KEYS[1], 4, 'NX')
            end
            return 1
            LUA, 1, self::KEY, ...array_map(Secrets::digest(...), array_slice($owners, 0, 64)));
    }

    /** @return array<string,true> */
    public function take(): array
    {
        return array_fill_keys($this->redis->spop(self::KEY, 250) ?? [], true);
    }
}
