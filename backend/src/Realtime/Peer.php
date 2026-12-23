<?php
declare(strict_types=1);

namespace Interaction\Realtime;

use Interaction\Security\Principal;

final class Peer
{
    public ?Principal $actor = null;
    public string $generation = '';
    public int $seq = 0;
    public int $lastAck = 0;
    public float $lastSeen;
    public float $sentAt = 0;
    public string $lastState = '';
    public int $frames = 0;
    public int $window;

    public function __construct()
    {
        $this->window = time();
        $this->lastSeen = microtime(true);
    }
}
