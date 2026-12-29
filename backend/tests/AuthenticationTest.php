<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Security\Limiter;
use YoursRemotely\Support\{Fault, Secrets};

final class AuthenticationTest extends ApiCase
{
    public function testOneTimeTicketCarriesAServiceClockSampleInMilliseconds(): void
    {
        $device = $this->enroll($this->member());
        $before = (int) floor(microtime(true) * 1000);
        $response = $this->send('POST', '/socket/ticket', ['protocol'=>2], $device['token']);
        self::assertIsInt($response['serverTimeMs']);
        self::assertGreaterThanOrEqual($before, $response['serverTimeMs']);
        self::assertLessThanOrEqual((int) floor(microtime(true) * 1000), $response['serverTimeMs']);
        self::assertSame(15, $response['expiresIn']);
    }

    public function testSignInLimitsAreSharedByClientsButIsolateTheSourceOfFailures(): void
    {
        $m = $this->member();
        $login = ['handle'=>$m['handle'], 'password'=>$m['password']];
        $wrong = ['handle'=>strtoupper($m['handle']), 'password'=>Secrets::id()];
        for ($i = 0; $i < 5; $i++) {
            $this->send('POST', '/auth/login', $wrong, status: 401);
            $this->send('POST', '/devices/enroll', $wrong + ['label'=>'Test'], status: 401);
        }
        $limited = $this->call('POST', '/auth/login', $login, headers: ['HTTP_X_FORWARDED_FOR'=>'192.0.2.2']);
        self::assertSame(429, $limited->getStatusCode());
        self::assertGreaterThan(0, (int) $limited->headers->get('Retry-After'));
        $this->send('POST', '/devices/enroll', $login + ['label'=>'Test'], status: 429);

        $this->ip = self::address();
        $this->send('POST', '/auth/login', $login);
        $this->enroll($m);
    }

    public function testOneIpv6NetworkIsOneSourceAndMappedIpv4StaysSeparate(): void
    {
        self::assertSame(Limiter::source('2001:db8:1:2::1'), Limiter::source('2001:DB8:1:2:ffff:ffff:ffff:ffff'));
        self::assertNotSame(Limiter::source('2001:db8:1:2::1'), Limiter::source('2001:db8:1:3::1'));
        self::assertSame('192.0.2.1', Limiter::source('192.0.2.1'));
        self::assertSame('192.0.2.1', Limiter::source('::ffff:192.0.2.1'));
        self::assertSame('local', Limiter::source('local'));

        $m = $this->member();
        $login = ['handle'=>$m['handle'], 'password'=>$m['password']];
        $network = substr($this->ip, 0, -1);
        for ($i = 1; $i <= 10; $i++) {
            $this->ip = $network.dechex($i);
            $this->send('POST', '/auth/login', ['password'=>Secrets::id()] + $login, status: 401);
        }
        $this->ip = $network.'ffff';
        $this->send('POST', '/auth/login', $login, status: 429);
        $this->ip = self::address();
        $this->send('POST', '/auth/login', $login);
    }

    public function testSignInRetainsBothTheIpAndHigherAccountWideCeilings(): void
    {
        $m = $this->member();
        $login = ['handle'=>$m['handle'], 'password'=>$m['password']];
        // Fill the independent counters without rerunning password hashing for each attempt.
        for ($i = 0; $i < 30; $i++) $this->s->limits->take('login-ip', Limiter::source($this->ip), 30, 300);
        $this->send('POST', '/auth/login', $login, status: 429);
        $this->ip = self::address();
        for ($i = 0; $i < 99; $i++) $this->s->limits->take('login-handle', $m['handle'], 100, 300);
        $this->send('POST', '/auth/login', $login);
        $this->ip = self::address();
        $this->send('POST', '/devices/enroll', $login + ['label'=>'Test'], status: 429);
    }

    public function testNativeSignupAndBrowserUseOneAccountWithoutCredentialConfusion(): void
    {
        $member = $this->desktopMember();
        $fields = ['handle' => $member['handle'], 'password' => $member['password'], 'label' => 'PC'];
        $this->send('POST', '/devices/register', $fields, status: 409);
        $next = ['handle' => 'next_'.bin2hex(random_bytes(5))] + $fields;
        $this->send('POST', '/devices/register', ['permissions'=>['shell']] + $next, status: 422);
        $this->send('POST', '/devices/register', ['password'=>'short'] + $next, status: 422);
        $this->send('POST', '/devices/register', ['owner'=>$member['id']] + $next, status: 422);
        $this->send('POST', '/devices/enroll', $next, status: 401);
        foreach (['/devices/register','/devices/enroll'] as $path) {
            $this->send('POST', $path, $fields + ['permissions'=>['message']], status: 422);
            $this->send('POST', $path, $fields + ['permissions'=>[]], status: 422);
        }
        $second = $this->enroll($member);
        $first = $member['device'];
        $this->send('DELETE', '/devices/'.$second['id'], [], $first['token'], 403);
        $this->send('DELETE', '/devices/'.$first['id'], [], $member['token']);
        $this->send('POST', '/socket/ticket', [], $first['token'], 401);
        $this->send('POST', '/socket/ticket', ['protocol'=>2], $second['token']);
    }

    public function testNewComputersHaveDistinctEditableNamesAndEmptyScopes(): void
    {
        $member = $this->desktopMember();
        $login = ['handle'=>$member['handle'], 'password'=>$member['password']];
        $signIn = fn (string $label) => $this->send('POST', '/devices/enroll', $login + ['label'=>$label], status: 201);
        $second = $signIn('Laptop');
        self::assertSame('Laptop (2)', $second['label']);
        self::assertSame([], $second['permissions']);
        $third = $signIn('laptop');
        self::assertSame('laptop (3)', $third['label']);
        $path = '/devices/'.$third['id'];
        $conflict = $this->send('PATCH', $path, ['label'=>'LAPTOP (2)', 'permissions'=>[]], $member['token'], 409);
        self::assertSame('device_name_taken', $conflict['error']);
        $this->send('PATCH', $path, ['label'=>'Studio', 'permissions'=>[]], $member['token']);
        self::assertSame('Laptop (3)', $signIn('Laptop')['label']);
        $long = str_repeat('🖥', 60);
        self::assertSame($long, $signIn($long)['label']);
        self::assertSame(str_repeat('🖥', 56).' (2)', $signIn($long)['label']);
        $profile = $this->send('GET', '/me', [], $member['token']);
        self::assertContains('Studio', array_column($profile['devices'], 'label'));
        foreach ($profile['devices'] as $device) self::assertSame([], $device['permissions']);
    }

    public function testStaleTabCannotActOnTheReplacementBrowserSession(): void
    {
        $old = $this->member();
        $new = $this->member();
        $stale = ['HTTP_X_YOURS_REMOTELY_SESSION' => $old['session']];
        foreach ([['GET','/me',[]], ['POST','/safety',['action'=>'pause']], ['POST','/socket/ticket',[]]] as [$method,$path,$data]) {
            $response = $this->call($method, $path, $data, $new['token'], $stale);
            self::assertSame(401, $response->getStatusCode());
            self::assertStringContainsString('session_changed', $response->getContent());
        }
        $current = $this->call('GET', '/me', [], $new['token'], ['HTTP_X_YOURS_REMOTELY_SESSION' => $new['session']]);
        self::assertSame(200, $current->getStatusCode());
        self::assertFalse($this->send('GET', '/me', [], $new['token'])['paused']);
    }

    public function testEmergencyStopWinsAgainstDelayedResumeOrLinkReactivation(): void
    {
        $m = $this->member();
        $d = $this->enroll($m);
        $gen = $this->online($d);
        $actor = $this->s->auth->identify($d['token']);
        $pause = $this->send('POST', '/safety', ['action'=>'pause'], $m['token']);
        $stop = $this->send('POST', '/safety', ['action'=>'emergency_stop'], $d['token']);
        self::assertGreaterThan($pause['safetyRevision'], $stop['safetyRevision']);
        foreach (['resume','enable_links'] as $action) {
            $this->send('POST','/safety', compact('action'), $m['token'], 422);
            $stale = $this->send('POST','/safety', ['action'=>$action, 'safetyRevision'=>$pause['safetyRevision']], $d['token'], 409);
            self::assertSame('safety_changed', $stale['error']);
        }
        $state = $this->s->state->snapshot($actor, $gen);
        self::assertTrue($state['paused'] && $state['linksSuspended']);
        self::assertSame($stop['safetyRevision'], $state['safetyRevision']);
        $resume = $this->send('POST','/safety', ['action'=>'resume', 'safetyRevision'=>$stop['safetyRevision']], $m['token']);
        self::assertFalse($resume['paused']);
        self::assertTrue($resume['linksSuspended']);
        $this->send('POST','/safety', ['action'=>'enable_links', 'safetyRevision'=>$stop['safetyRevision']], $m['token'], 409);
        $this->send('POST','/safety', ['action'=>'emergency_stop'], $d['token']);
        self::assertTrue($this->send('GET', '/me', [], $m['token'])['paused']);
    }

    public function testPasswordRotationDefaultsToEndingAllAccess(): void
    {
        $m = $this->member();
        $d = $this->enroll($m);
        $other = $this->enroll($m);
        $generation = $this->online($d);
        $friend = $this->member();
        $grant = $this->grant($this->friends($m, $friend), $m, $d);
        $invite = $this->send('POST', '/invitations', ['kind'=>'friend','label'=>'Friends'], $m['token'], 201);
        $link = $this->send('POST', '/links', [
            'delivery'=>'automatic', 'safetyRevision'=>$this->safetyVersion($m['token']),
            'deviceId'=>$d['id'], 'permissions'=>['message'], 'singleUse'=>false, 'label'=>'Guests',
        ], $m['token'], 201);
        $secret = ['token'=>parse_url($link['url'], PHP_URL_FRAGMENT)];
        $visit = $this->send('POST', '/guest/access', $secret, status: 201);
        $id = $this->send('POST', '/requests', $this->message(), $visit['token'], 201)['id'];
        $this->command($id, $d, $generation, 'claim');
        $this->command($id, $d, $generation, 'start');
        $ticket = $this->send('POST', '/socket/ticket', ['protocol'=>2], $other['token'])['ticket'];
        $this->send('PATCH', '/me/password', [
            'password'=>$m['password'], 'newPassword'=>Secrets::token('p'),
        ], $m['token']);
        foreach ([$d, $other] as $retired) {
            $this->send('GET', '/me', [], $retired['accountToken'], 401);
            $this->send('POST', '/socket/ticket', ['protocol'=>2], $retired['token'], 401);
            $this->send('POST', '/requests', $this->message(), $retired['accountToken'], 401);
        }
        $this->send('GET', '/me', [], $m['token'], 401);
        $this->send('GET', '/guest/session', [], $visit['token'], 410);
        $this->send('POST', '/guest/access', $secret, status: 404);
        $this->send('POST', '/invitations/preview', ['token'=>parse_url($invite['url'], PHP_URL_FRAGMENT)], status: 410);
        self::assertSame(0, $this->s->db->value('SELECT COUNT(*) FROM permissions WHERE id = ?', [$grant]));
        self::assertSame('cancelled', $this->s->db->value('SELECT status FROM interactions WHERE id = ?', [$id]));
        self::assertNull($this->s->db->value('SELECT config FROM interactions WHERE id = ?', [$id]));
        $this->expectException(Fault::class);
        $this->s->auth->redeem($ticket);
    }

    public function testNewEnrollmentInvalidatesTheReviewedSetButNeverBlocksDefaultEviction(): void
    {
        $m = $this->member();
        $first = $this->enroll($m);
        $review = ['keepDesktops'=>true, 'expectedDeviceIds'=>[$first['id']]];
        $second = $this->enroll($m);
        $change = ['password'=>$m['password'], 'newPassword'=>Secrets::token('p')];
        foreach ([['keepDesktops'=>1], ['keepDesktops'=>true], ['expectedDeviceIds'=>[]],
            ['keepDesktops'=>true, 'expectedDeviceIds'=>[$first['id'], $first['id']]]] as $bad) {
            $this->send('PATCH', '/me/password', $change + $bad, $m['token'], 422);
        }
        $stale = $this->send('PATCH', '/me/password', $change + $review, $m['token'], 409);
        self::assertSame('devices_changed', $stale['error']);
        $this->send('PATCH', '/me/password', $change + ['keepDesktops'=>false], $m['token']);
        foreach ([$first, $second] as $retired) $this->send('GET', '/me', [], $retired['accountToken'], 401);
    }

    public function testPasswordRotationExpiresBrowserProofsAndKeepsOnlyExplicitlyReviewedDesktops(): void
    {
        $m = $this->member();
        $other = $this->member();
        $device = $this->enroll($m);
        $grant = $this->grant($this->friends($m, $other), $m, $device);
        $link = $this->send('POST', '/links', [
            'delivery'=>'automatic', 'safetyRevision'=>$this->safetyVersion($m['token']),
            'deviceId'=>$device['id'], 'permissions'=>['message'], 'singleUse'=>false, 'label'=>'Guests',
        ], $m['token'], 201);
        $visit = $this->send('POST', '/guest/access', ['token'=>parse_url($link['url'], PHP_URL_FRAGMENT)], status: 201);
        $old = ['handle' => $m['handle'], 'password' => $m['password']];
        $second = $this->call('POST', '/auth/login', $old)->headers->getCookies()[0]->getValue();
        $ticket = $this->send('POST', '/socket/ticket', [], $second)['ticket'];
        $change = ['password' => $m['password'], 'newPassword' => Secrets::token('p')];
        $path = '/me/password';
        $this->send('PATCH', $path, $change, null, 401);
        $this->send('PATCH', $path, $change, $device['token'], 403);
        $this->send('PATCH', $path, $change, $other['token'], 403);
        $this->send('PATCH', $path, $change + ['owner' => $other['id']], $m['token'], 422);
        $this->send('PATCH', $path, ['newPassword'=>'short'] + $change, $m['token'], 422);
        $this->send('PATCH', $path, ['newPassword'=>$m['password']] + $change, $m['token'], 422);
        $this->send('PATCH', $path, ['password'=>Secrets::token('p')] + $change, $m['token'], 403);
        self::assertCount(2, $this->send('GET', '/me', [], $second)['sessions']);

        $response = $this->call('PATCH', $path, $change + [
            'keepDesktops'=>true, 'expectedDeviceIds'=>[$device['id']],
        ], $m['token']);
        self::assertSame(200, $response->getStatusCode());
        self::assertTrue($response->headers->getCookies()[0]->isCleared());
        foreach ([$m['token'], $second] as $browser) {
            $this->send('GET', '/me', [], $browser, 401);
            $this->send('POST', '/socket/ticket', [], $browser, 401);
        }
        try {
            $this->s->auth->redeem($ticket);
            self::fail('An old browser ticket survived a password change');
        } catch (Fault $error) {
            self::assertSame(401, $error->status);
        }
        $this->send('POST', '/auth/login', $old, status: 401);
        $this->send('POST', '/devices/enroll', $old + ['label'=>'New'], status: 401);
        $this->send('POST', '/socket/ticket', ['protocol' => 2], $device['token']);
        $this->send('GET', '/me', [], $device['accountToken']);
        $this->send('GET', '/guest/session', [], $visit['token']);
        self::assertSame($grant, $this->s->db->value('SELECT id FROM permissions WHERE id = ?', [$grant]));
        $this->send('GET', '/me', [], $other['token']);
        $login = $this->call('POST', '/auth/login', ['password'=>$change['newPassword']] + $old);
        self::assertSame(200, $login->getStatusCode());
        $fresh = $login->headers->getCookies()[0]->getValue();
        self::assertCount(1, $this->send('GET', '/me', [], $fresh)['sessions']);
        $audit = $this->send('GET', '/activity', [], $fresh)['audit'];
        self::assertContains('password_changed', array_column($audit, 'event'));
        self::assertStringNotContainsString($change['newPassword'], json_encode($audit, JSON_THROW_ON_ERROR));
    }

    public function testBoundBrowserSessionsWithoutDenyingTheNewestLogin(): void
    {
        $owner = $this->member();
        $other = $this->member();
        $now = time();
        $this->s->db->execute('UPDATE sessions SET created_at = ? WHERE id = ?', [$now-5000, $owner['session']]);
        // 23 live sessions plus an expired one, in addition to the owner's original session.
        for ($i = 0; $i < 24; $i++) {
            $this->s->db->execute(
                'INSERT INTO sessions (id, user_id, digest, label, expires_at, created_at) VALUES (?,?,?,?,?,?)',
                [Secrets::id(), $owner['id'], Secrets::digest(Secrets::token('w')), 'Test', $now + ($i ? 300 : -1), $now-60-$i]
            );
        }
        $login = $this->call('POST', '/auth/login', ['handle' => $owner['handle'], 'password' => $owner['password']]);
        self::assertSame(200, $login->getStatusCode());
        $new = $login->headers->getCookies()[0]->getValue();
        self::assertCount(24, $this->send('GET', '/me', [], $new)['sessions']);
        $this->send('GET', '/me', [], $owner['token'], 401);
        self::assertCount(1, $this->send('GET', '/me', [], $other['token'])['sessions']);
        $audit = $this->send('GET', '/activity', [], $new)['audit'];
        self::assertSame(1, array_column($audit, 'context', 'event')['session_limit']['ended']);
    }

    public function testPasswordProofLimitIncludesBothSensitiveActions(): void
    {
        $m = $this->member();
        $wrong = ['password' => Secrets::token('p'), 'newPassword' => Secrets::token('p')];
        for ($i = 0; $i < 5; $i++) {
            $this->send('PATCH', '/me/password', $wrong, $m['token'], 403);
        }
        $this->send('DELETE', '/me', ['password' => $m['password']], $m['token'], 429);
        $this->send('POST', '/safety', ['action'=>'emergency_stop'], $m['token']);
        self::assertTrue($this->send('GET', '/me', [], $m['token'])['paused']);
    }

    public function testSessionRevocationAndAccountRemoval(): void
    {
        $m = $this->member();
        $credentials = ['handle' => $m['handle'], 'password' => $m['password']];
        $this->send('POST', '/auth/login', ['password' => 'incorrect'] + $credentials, status: 401);
        $this->send('POST', '/auth/register', $credentials + ['displayName' => 'Duplicate'], status: 409);
        $hash = $this->s->db->value('SELECT password_hash FROM users WHERE id = ?', [$m['id']]);
        self::assertStringStartsWith('$argon2id$', $hash);
        self::assertTrue(password_verify($m['password'], $hash));
        $new = $this->call('POST', '/auth/login', $credentials)->headers->getCookies()[0]->getValue();
        $this->send('DELETE', '/sessions/'.$m['session'], [], $new);
        $this->send('GET', '/me', [], $m['token'], 401);
        $account = $this->send('PATCH', '/me', ['displayName' => 'Nowa nazwa', 'locale' => 'pl', 'rewardsEnabled' => true, 'safetyRevision' => 0], $new);
        self::assertSame('pl', $account['locale']);
        self::assertCount(1, $account['sessions']);
        $device = $this->enroll($m);
        $this->send('DELETE', '/me', ['password' => 'wrong'], $new, 403);
        $this->send('DELETE', '/me', ['password' => $m['password']], $new);
        $this->send('GET', '/me', [], $new, 401);
        $this->send('POST', '/socket/ticket', ['protocol' => 2], $device['token'], 401);
        self::assertSame(0, $this->s->db->value('SELECT COUNT(*) FROM audit WHERE owner_id = ?', [$m['id']]));
    }

    public function testCrossAccountAndDeviceIsolation(): void
    {
        $a = $this->member();
        $b = $this->member();
        $d1 = $this->enroll($a, []);
        $d2 = $this->enroll($a, ['quiz']);
        $this->send('DELETE', '/devices/'.$d1['id'], [], $b['token'], 404);
        $this->send('DELETE', '/sessions/'.$a['session'], [], $b['token'], 404);
        $this->send('DELETE', '/devices/'.$d1['id'], [], $d2['token'], 403);
        $this->send('GET', '/me', [], $d1['token'], 403);
        $this->send('POST', '/devices/enroll', [
            'handle' => $a['handle'], 'password' => $b['password'], 'label' => 'bad'
        ], $b['token'], 401);
        self::assertCount(2, $this->send('GET', '/me', [], $a['token'])['devices']);
        $this->send('DELETE', '/devices/'.$d1['id'], [], $a['token']);
        $this->send('POST', '/socket/ticket', [], $d1['token'], 401);
        $this->send('POST', '/socket/ticket', ['protocol' => 2], $d2['token']);
        $this->send('POST', '/auth/logout', [], $a['token']);
        $this->send('GET', '/me', [], $a['token'], 401);
        $this->send('POST', '/socket/ticket', ['protocol' => 2], $d2['token']);
    }

    public function testTicketIsSingleUseAndRevocable(): void
    {
        $owner = $this->member();
        $this->send('POST','/socket/ticket', ['role'=>'device'], $owner['token'], 422);
        $ticket = $this->send('POST', '/socket/ticket', [], $owner['token'])['ticket'];
        self::assertSame($owner['session'], $this->s->auth->redeem($ticket)->id);
        try {
            $this->s->auth->redeem($ticket);
            self::fail('Reused ticket');
        } catch (Fault $fault) {
            self::assertSame(401, $fault->status);
        }
        $ticket = $this->send('POST', '/socket/ticket', [], $owner['token'])['ticket'];
        $this->send('POST', '/auth/logout', [], $owner['token']);
        $this->expectException(Fault::class);
        $this->s->auth->redeem($ticket);
    }

    public function testHeaderGuardsAndInvalidSecrets(): void
    {
        $this->send('GET', '/me', [], Secrets::token('w'), 401);
        $this->send('POST', '/auth/register', ['handle' => 'ok_name', 'displayName' => 'A', 'password' => 'short'], status: 422);
        foreach ([
            ['HTTP_ORIGIN' => 'https://other.invalid'],
            ['HTTP_X_YOURS_REMOTELY_CLIENT' => ''],
        ] as $headers) {
            self::assertSame(403, $this->call('POST', '/auth/login', headers: $headers)->getStatusCode());
        }
        self::assertSame(415, $this->call('POST', '/auth/login', headers: ['CONTENT_TYPE' => 'text/plain'])->getStatusCode());
        $this->send('POST', '/auth/login', ['large' => str_repeat('x', 65536)], status: 413);
        $this->send('GET', '/not-a-route', status: 404);
    }
}
