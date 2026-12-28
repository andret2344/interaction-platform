<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Realtime\Peer;
use YoursRemotely\Security\Principal;
use YoursRemotely\Support\Fault;
use PHPUnit\Framework\TestCase;

final class PeerTest extends TestCase
{
    private function authenticated(): Peer
    {
        $peer = new Peer(0);
        $peer->actor = new Principal('member', 'test', 'owner', time() + 60);
        return $peer;
    }

    public function testAdmissionAndAcksUseMonotonicDeadlines(): void
    {
        $pending = new Peer(50);
        self::assertFalse($pending->expired(53.9));
        self::assertTrue($pending->expired(54));
        $peer = $this->authenticated();
        self::assertSame(1, $peer->sent(0));
        self::assertSame(2, $peer->sent(2));
        $peer->acknowledge(1, 4);
        self::assertFalse($peer->expired(7.4));
        self::assertTrue($peer->expired(7.5));
        $this->expectException(Fault::class);
        $this->expectExceptionMessage('ack_timeout');
        $peer->acknowledge(2, 7.5);
    }

    public function testAcksMustMatchOutstandingSequenceInOrder(): void
    {
        $peer = $this->authenticated();
        $peer->sent(0);
        $peer->sent(1);
        foreach ([2, 3, 0, -1] as $wrong) {
            try {
                $peer->acknowledge($wrong, 1);
                self::fail('Invalid sequence accepted');
            } catch (Fault $error) {
                self::assertSame('bad_ack', $error->error);
            }
        }
        $peer->acknowledge(1, 2);
        $peer->acknowledge(2, 3);
        $this->expectException(Fault::class);
        $peer->acknowledge(2, 4);
    }

    public function testMissingAcksCannotGrowAnUnboundedQueue(): void
    {
        $peer = $this->authenticated();
        for ($i = 1; $i <= 12; ++$i) self::assertSame($i, $peer->sent(0.1 * $i));
        $this->expectException(Fault::class);
        $peer->sent(1.3);
    }
}
