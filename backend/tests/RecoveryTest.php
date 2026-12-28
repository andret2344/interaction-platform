<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Support\{Fault, Secrets};

final class RecoveryTest extends ApiCase
{
    public function testRecoveryPreservesPendingAndSentCodesAcrossSourcesUntilExpiry(): void
    {
        $email = Secrets::id().'@example.invalid';
        $m = $this->desktopMember($email);
        $this->send('POST', '/me/email/verify', ['code'=>$this->mailCode($email, 'verify')], $m['token']);
        $response = $this->send('POST', '/auth/recover', ['email'=>Secrets::id().'@example.invalid']);
        $pending = fn () => $this->s->db->one("SELECT id, expires_at, attempts FROM account_codes
            WHERE owner_id = ? AND purpose = 'reset'", [$m['id']]);
        $this->send('POST', '/auth/recover', compact('email'));
        $job = $pending();
        self::assertNotNull($job);
        self::assertSame($response, $this->send('POST', '/auth/recover', ['email'=>strtoupper($email)]));
        self::assertSame($job, $pending());
        $code = $this->mailCode($email, 'reset');
        $source = $this->ip;
        // Even a full distributed window cannot replace a delivered code or cause a second delivery.
        for ($i = 0; $i < 10; $i++) {
            $this->ip = $i === 0 ? $source : $source.':'.$i;
            for ($n = 0; $n < ($i === 0 ? 2 : 4); $n++) {
                self::assertSame($response, $this->send('POST', '/auth/recover', compact('email')));
            }
            $this->send('POST', '/auth/recover', compact('email'), status: 429);
        }
        $this->ip = $source.':a';
        $this->send('POST', '/auth/recover', compact('email'), status: 429);
        self::assertFalse($this->s->codes->dispatch(static fn () => true));
        $job['attempts'] = 1;
        self::assertSame($job, $pending());
        self::assertTrue(hash_equals(Secrets::digest($code),
            $this->s->db->value('SELECT digest FROM account_codes WHERE owner_id = ?', [$m['id']])));
        $this->send('POST', '/auth/reset', compact('email', 'code') + ['newPassword'=>Secrets::token('p')]);
    }

    public function testRecoveryAndCodeAttemptsFromOneIpDoNotDenyAnotherIp(): void
    {
        $email = Secrets::id().'@example.invalid';
        $m = $this->desktopMember($email);
        $this->send('POST', '/me/email/verify', ['code'=>$this->mailCode($email, 'verify')], $m['token']);
        for ($i = 0; $i < 4; $i++) $this->send('POST', '/auth/recover', compact('email'));
        $this->send('POST', '/auth/recover', ['email'=>strtoupper($email)], status: 429);
        $code = $this->mailCode($email, 'reset');
        $body = compact('email', 'code') + ['newPassword'=>Secrets::token('p')];
        $wrong = ($code[0] === 'A' ? 'B' : 'A').substr($code, 1);
        for ($i = 0; $i < 8; $i++) $this->send('POST', '/auth/reset', ['code'=>$wrong] + $body, status: 422);
        $this->send('POST', '/auth/reset', $body, status: 429);
        $this->ip .= ':1';
        self::assertSame(['requested'=>true], $this->send('POST', '/auth/recover', ['email'=>strtoupper($email)]));
        self::assertFalse($this->s->codes->dispatch(static fn () => true));
        $this->send('POST', '/auth/reset', $body);
    }

    public function testExpiredRecoveryCanBeRequestedAgainAndGuessingHasASharedCeiling(): void
    {
        $email = Secrets::id().'@example.invalid';
        $m = $this->desktopMember($email);
        $this->send('POST', '/me/email/verify', ['code'=>$this->mailCode($email, 'verify')], $m['token']);
        $this->send('POST', '/auth/recover', compact('email'));
        $old = $this->mailCode($email, 'reset');
        $this->s->db->execute('UPDATE account_codes SET expires_at = ? WHERE owner_id = ?', [time(), $m['id']]);
        $this->send('POST', '/auth/recover', compact('email'));
        $code = $this->mailCode($email, 'reset');
        $body = compact('email', 'code') + ['newPassword'=>Secrets::token('p')];
        $this->send('POST', '/auth/reset', ['code'=>$old] + $body, status: 422);
        $this->send('POST', '/auth/reset', ['code'=>substr($code, 0, 16)] + $body, status: 422);
        for ($i = 2; $i < 80; $i++) $this->s->limits->take('reset-code', $email, 80, 900);
        $this->ip .= ':2';
        $this->send('POST', '/auth/reset', $body, status: 429);
    }

    public function testVerificationIsPrivateBoundExpiringAndSingleUse(): void
    {
        $email = Secrets::id().'@example.invalid';
        $m = $this->desktopMember($email);
        $device = $m['device']['token'];
        $other = $this->member();
        $status = $this->send('GET', '/me/email', [], $device);
        self::assertSame(['verified'=>false, 'pending'=>true], $status);
        $code = $this->mailCode($email, 'verify');
        $this->send('POST', '/me/email/verify', compact('code'), $other['token'], 422);
        self::assertSame(['requested'=>true], $this->send('POST', '/auth/recover', compact('email')));
        self::assertFalse($this->s->codes->dispatch(static fn () => true));
        $password = $m['password'];
        $this->send('POST', '/me/email', ['password'=>Secrets::id(), 'email'=>$email], $device, 403);
        $this->send('POST', '/me/email', ['password'=>$password, 'email'=>"name@example.invalid\nBcc: other@example.invalid"], $device, 422);
        $this->send('POST', '/me/email', compact('email', 'password'), $m['token']);
        $this->send('POST', '/me/email/verify', compact('code'), $device, 422);
        $code = $this->mailCode($email, 'verify');
        $this->s->db->execute('UPDATE account_codes SET expires_at = ? WHERE owner_id = ?', [time(), $m['id']]);
        $this->send('POST', '/me/email/verify', compact('code'), $device, 422);
        $this->send('POST', '/me/email', compact('email', 'password'), $device);
        $code = $this->mailCode($email, 'verify');
        $verified = $this->send('POST', '/me/email/verify', compact('code'), $device);
        self::assertSame(['verified'=>true, 'pending'=>false], $verified);
        $this->send('POST', '/me/email/verify', compact('code'), $device, 422);
        $this->send('POST', '/me/email', ['email'=>$email,'password'=>$other['password']], $other['token']);
        $this->send('POST', '/me/email/verify', ['code'=>$this->mailCode($email, 'verify')], $other['token'], 409);
        self::assertFalse($this->send('GET', '/me/email', [], $other['token'])['verified']);
        $audit = json_encode($this->send('GET', '/activity/security', [], $m['token']), JSON_THROW_ON_ERROR);
        self::assertFalse(str_contains($audit, $email) || str_contains($audit, $code));
    }

    public function testRecoveryReplacesPasswordAndInvalidatesSessionsAndOutstandingTickets(): void
    {
        $email = Secrets::id().'@example.invalid';
        $m = $this->desktopMember($email);
        $device = $m['device']['token'];
        $this->send('POST', '/me/email/verify', ['code'=>$this->mailCode($email, 'verify')], $m['token']);
        $unknown = $this->send('POST', '/auth/recover', ['email'=>Secrets::id().'@example.invalid']);
        $known = $this->send('POST', '/auth/recover', compact('email'));
        self::assertSame($unknown, $known);
        $code = $this->mailCode($email, 'reset');
        $digest = $this->s->db->value('SELECT digest FROM account_codes WHERE owner_id = ?', [$m['id']]);
        self::assertTrue(hash_equals(Secrets::digest($code), $digest));
        $ticket = $this->send('POST', '/socket/ticket', ['protocol' => 2], $device)['ticket'];
        $next = ['email'=>strtoupper($email), 'code'=>$code, 'newPassword'=>Secrets::token('p')];
        $this->send('POST', '/auth/reset', ['newPassword'=>'short'] + $next, status: 422);
        $this->send('POST', '/auth/reset', ['email'=>Secrets::id().'@example.invalid'] + $next, status: 422);
        $this->send('POST', '/auth/reset', $next);
        $this->send('POST', '/auth/reset', $next, status: 422);
        $this->send('GET', '/me', [], $m['token'], 401);
        $this->send('GET', '/me', [], $m['device']['accountToken'], 401);
        self::assertSame(0, $this->s->db->value('SELECT COUNT(*) FROM desktop_accounts WHERE device_id = ?', [$m['device']['id']]));
        $this->send('POST', '/socket/ticket', ['protocol' => 2], $device, 401);
        $this->send('POST', '/auth/login', ['handle'=>$m['handle'], 'password'=>$m['password']], status: 401);
        $this->send('POST', '/auth/login', ['handle'=>$m['handle'], 'password'=>$next['newPassword']]);
        $this->expectException(Fault::class);
        $this->s->auth->redeem($ticket);
    }

    public function testLogoutEverywhereRequiresFreshProofAndEndsActiveWork(): void
    {
        $owner = $this->member();
        $a = $this->enroll($owner);
        $b = $this->enroll($owner);
        $this->online($a);
        $link = $this->send('POST', '/links', [
            'delivery' => 'automatic', 'safetyRevision' => $this->safetyVersion($owner['token']),
            'deviceId'=>$a['id'], 'permissions'=>['message'], 'expiresIn'=>600,
            'label'=>'Private', 'singleUse'=>false,
        ], $owner['token'], 201);
        $token = parse_url($link['url'], PHP_URL_FRAGMENT);
        $guest = $this->send('POST', '/guest/access', compact('token'), status: 201);
        $id = $this->send('POST', '/requests', $this->message(), $guest['token'], 201)['id'];
        $password = $owner['password'];
        $this->send('POST', '/auth/logout-all', compact('password'), $guest['token'], 403);
        $this->send('POST', '/auth/logout-all', ['password'=>Secrets::id()], $b['token'], 403);
        $ticket = $this->send('POST', '/socket/ticket', ['protocol'=>2], $a['token'])['ticket'];
        $this->send('POST', '/auth/logout-all', compact('password'), $owner['token']);
        // A clock correction must never restore a retired session or outstanding ticket.
        $this->s->db->execute('UPDATE devices SET expires_at = ? WHERE owner_id = ?', [time()+3600, $owner['id']]);
        foreach ([$a, $b] as $device) {
            $this->send('GET', '/me', [], $device['accountToken'], 401);
            self::assertSame(0, $this->s->db->value('SELECT COUNT(*) FROM desktop_accounts WHERE device_id = ?', [$device['id']]));
        }
        foreach ([$a['token'], $b['token'], $owner['token']] as $credential) {
            $this->send('POST', '/socket/ticket', [], $credential, 401);
        }
        $this->send('GET', '/guest/session', [], $guest['token'], 410);
        self::assertSame('cancelled', $this->s->db->value('SELECT status FROM interactions WHERE id = ?', [$id]));
        self::assertNull($this->s->db->value('SELECT config FROM interactions WHERE id = ?', [$id]));
        $this->expectException(Fault::class);
        $this->s->auth->redeem($ticket);
    }

    public function testRecoveryAttemptsAreLimitedEvenForUnknownAddresses(): void
    {
        $email = Secrets::id().'@example.invalid';
        for ($i = 0; $i < 4; $i++) $this->send('POST', '/auth/recover', compact('email'));
        $this->send('POST', '/auth/recover', compact('email'), status: 429);
        self::assertFalse($this->s->codes->dispatch(static fn () => true));
    }
}
