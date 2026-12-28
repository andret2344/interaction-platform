<?php
declare(strict_types=1);

namespace YoursRemotely\Realtime;

use YoursRemotely\Security\Principal;
use YoursRemotely\Support\Fault;

final class Peer
{
    public ?Principal $actor = null;
    public string $generation = '';
    public string $ownerKey = '';
    public float $nextCheck = 0;
    public int $seq = 0;
    public float $sentAt = 0;
    public string $lastState = '';
    public int $frames = 0;
    public int $window;
    private readonly float $connectedAt;
    private int $lastAck = 0;
    private float $lastSeen;
    /** @var array<int,float> Old frames must not keep a stalled receiver online. */
    private array $outstanding = [];

    public function __construct(?float $now = null)
    {
        $this->window = time();
        $this->lastSeen = $this->connectedAt = $now ?? self::now();
    }

    public static function now(): float
    {
        return hrtime(true) / 1e9;
    }

    public function expired(float $now): bool
    {
        if (!$this->actor) return $now - $this->connectedAt >= 4;
        return $now - $this->lastSeen >= 5.5 ||
            ($this->outstanding && $now - reset($this->outstanding) >= 5.5);
    }

    public function sent(float $now): int
    {
        Fault::require(count($this->outstanding) < 12, 'ack_timeout', 409);
        $this->sentAt = $now;
        $this->outstanding[++$this->seq] = $now;
        return $this->seq;
    }

    public function acknowledge(int $seq, float $now): void
    {
        Fault::require(!$this->expired($now), 'ack_timeout', 409);
        Fault::require($seq === $this->lastAck + 1 && isset($this->outstanding[$seq]), 'bad_ack', 409);
        unset($this->outstanding[$seq]);
        $this->lastAck = $seq;
        $this->lastSeen = $now;
    }
}
