<?php
declare(strict_types=1);

namespace Interaction\Tests;

use Interaction\Support\{Fault, Secrets};

final class AuthenticationTest extends ApiCase
{
    public function testStaleTabCannotActOnTheReplacementBrowserSession(): void
    {
        $old = $this->member();
        $new = $this->member();
        $stale = ['HTTP_X_INTERACTION_SESSION' => $old['session']];
        foreach ([['GET','/me',[]], ['POST','/safety',['action'=>'pause']], ['POST','/socket/ticket',[]]] as [$method,$path,$data]) {
            $response = $this->call($method, $path, $data, $new['token'], $stale);
            self::assertSame(401, $response->getStatusCode());
            self::assertStringContainsString('session_changed', $response->getContent());
        }
        $current = $this->call('GET', '/me', [], $new['token'], ['HTTP_X_INTERACTION_SESSION' => $new['session']]);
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
        $this->send('POST', '/socket/ticket', [], $device['token'], 401);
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
            'handle' => $a['handle'], 'password' => $b['password'], 'label' => 'bad', 'permissions' => ['message']
        ], $b['token'], 401);
        self::assertCount(2, $this->send('GET', '/me', [], $a['token'])['devices']);
        $this->send('DELETE', '/devices/'.$d1['id'], [], $a['token']);
        $this->send('POST', '/socket/ticket', [], $d1['token'], 401);
        $this->send('POST', '/socket/ticket', [], $d2['token']);
        $this->send('POST', '/auth/logout', [], $a['token']);
        $this->send('GET', '/me', [], $a['token'], 401);
        $this->send('POST', '/socket/ticket', [], $d2['token']);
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
            ['HTTP_X_INTERACTION_CLIENT' => ''],
        ] as $headers) {
            self::assertSame(403, $this->call('POST', '/auth/login', headers: $headers)->getStatusCode());
        }
        self::assertSame(415, $this->call('POST', '/auth/login', headers: ['CONTENT_TYPE' => 'text/plain'])->getStatusCode());
        $this->send('POST', '/auth/login', ['large' => str_repeat('x', 65536)], status: 413);
        $this->send('GET', '/not-a-route', status: 404);
    }
}
