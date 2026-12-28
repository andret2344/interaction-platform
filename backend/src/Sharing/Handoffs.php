<?php
declare(strict_types=1);

namespace YoursRemotely\Sharing;

use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Support\{Fault, Input, Secrets};
use Predis\Client;

/** Only an opaque, one-use code crosses the operating system's protocol handler. */
final readonly class Handoffs
{
    public function __construct(
        private Client $redis,
        private Limiter $limits,
        private Auth $auth,
        private Invitations $invitations,
    ) {}

    private function issue(string $reference, ?int $expires): array
    {
        $now = time();
        $until = min($now + 90, $expires ?? PHP_INT_MAX);
        Fault::require($until > $now, 'link_expired', 410);
        $code = Secrets::token('h');
        $this->redis->setex('handoff:launch:'.Secrets::digest($code), $until - $now, $reference);
        return ['code'=>$code, 'expiresAt'=>$until];
    }

    public function invitation(Input $input, string $ip): array
    {
        $this->limits->take('handoff-launch', $ip, 20);
        [$id, $expires] = $this->invitations->handoffReference($input);
        return $this->issue('i:'.$id, $expires);
    }

    public function guest(Principal $actor, Input $input, string $ip): array
    {
        $actor->require('guest');
        $input->only();
        $this->limits->take('handoff-launch', $ip, 20);
        $this->limits->take('handoff-guest', $actor->id, 6);
        return $this->issue('g:'.$actor->id, $actor->expires);
    }

    private function consume(string $bucket, #[\SensitiveParameter] string $token): string
    {
        $stored = $this->redis->eval("return redis.call('GETDEL',KEYS[1])", 1,
            'handoff:'.$bucket.':'.Secrets::digest($token));
        Fault::require(is_string($stored) && preg_match('/^[gi]:[a-f0-9]{32}$/D', $stored) === 1, 'handoff_expired', 410);
        return $stored;
    }

    public function redeem(Input $input, string $ip): array
    {
        $this->limits->take('handoff-redeem', $ip, 30);
        $code = $input->only('code')->pattern('code', '/^h_[A-Za-z0-9_-]{43}$/D');
        $reference = $this->consume('launch', $code);
        $id = substr($reference, 2);
        if ($reference[0] === 'g') return $this->auth->guestAlias($id);

        // Room to register or sign in locally. A preview never accepts an invitation.
        $preview = $this->invitations->handoffPreview($id);
        $now = time();
        $until = min($now + 600, $preview['expiresAt'] ?? PHP_INT_MAX);
        Fault::require($until > $now, 'link_expired', 410);
        $ticket = Secrets::token('x');
        $this->redis->setex('handoff:join:'.Secrets::digest($ticket), $until - $now, $reference);
        return $preview + ['ticket'=>$ticket, 'validUntil'=>$until];
    }

    public function accept(Principal $actor, Input $input, string $ip): array
    {
        $actor->require('desktop');
        $this->limits->take('handoff-accept', $ip, 30);
        $ticket = $input->only('ticket')->pattern('ticket', '/^x_[A-Za-z0-9_-]{43}$/D');
        $reference = $this->consume('join', $ticket);
        Fault::require($reference[0] === 'i', 'handoff_expired', 410);
        return $this->invitations->acceptHandoff($actor, substr($reference, 2), $ip);
    }
}
