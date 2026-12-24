<?php
declare(strict_types=1);

namespace Interaction\Tests;

use Interaction\Support\{Json, Secrets};

final class OpenLinksTest extends ApiCase
{
    private function link(array $owner, array $device, array $overrides = []): array
    {
        $data = $overrides + [
            'label' => 'Share', 'deviceId' => $device['id'], 'permissions' => ['message'],
            'expiresIn' => 3600, 'singleUse' => false,
        ];
        $response = $this->send('POST', '/links', $data, $owner['token'], 201);
        $token = parse_url($response['url'], PHP_URL_FRAGMENT);
        $listing = Json::encode($this->send('GET', '/links', [], $owner['token']));
        self::assertStringNotContainsString($token, $listing);
        self::assertStringNotContainsString('pin_hash', $listing);
        return [$response['link']['id'], $token];
    }

    private function join(string $token, array $extra = []): string
    {
        return $this->send('POST', '/guest/access', $extra + ['token' => $token], status: 201)['token'];
    }

    public function testPinExpiryAndAbuseControls(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        [$id, $token] = $this->link($owner, $device, ['pin' => '012345', 'maxGuests' => 1]);
        $this->send('POST', '/guest/access', ['token' => Secrets::token('l')], status: 404);
        $this->send('POST', '/guest/access', ['token' => 'bad'], status: 422);
        self::assertSame('pin_required', $this->send('POST', '/guest/access', compact('token'), status: 401)['error']);
        self::assertSame('invalid_pin', $this->send('POST', '/guest/access', ['token' => $token, 'pin' => '000000'], status: 401)['error']);
        $guest = $this->join($token, ['pin' => '012345']);
        $this->send('POST', '/guest/access', ['token' => $token, 'pin' => '012345'], status: 409);
        $this->send('POST', '/guest/access', ['token' => $token, 'pin' => '000000'], status: 401);
        $this->send('POST', '/guest/access', ['token' => $token, 'pin' => '000000'], status: 401);
        $this->send('POST', '/guest/access', ['token' => $token, 'pin' => '000000'], status: 429);
        $this->s->db->execute('UPDATE open_links SET expires_at = ? WHERE id = ?', [time() - 1, $id]);
        self::assertSame('link_expired', $this->send('GET', '/guest/session', [], $guest, 410)['error']);
        $this->send('POST', '/guest/access', compact('token'), status: 410);
        $this->send('POST', '/requests', $this->message(), $guest, 410);
    }

    public function testScopeIsolationLimitsAndResultHistory(): void
    {
        $owner = $this->member();
        $other = $this->member();
        $device = $this->enroll($owner, ['message', 'reaction']);
        $generation = $this->online($device);
        [$id, $token] = $this->link($owner, $device, ['maxRequests' => 1]);
        $this->send('DELETE', "/links/$id", [], $other['token'], 404);
        $this->send('GET', "/links/$id/visits", [], $other['token'], 404);
        $guest = $this->join($token);
        $guest2 = $this->join($token);
        self::assertSame(['message'], $this->send('GET', '/guest/session', [], $guest)['permissions']);
        $this->send('GET', '/me', [], $guest, 403);
        $this->send('POST', '/requests', $this->message(['grantId' => $id]), $guest, 422);
        $this->send('POST', '/requests', $this->message(['kind' => 'reaction', 'config' => ['symbol' => 'clap']]), $guest, 403);
        $this->send('POST', '/requests', $this->message(['duration' => 9000]), $guest, 422);
        $body = $this->message();
        $request = $this->send('POST', '/requests', $body, $guest, 201)['id'];
        $this->send('POST', '/requests', $body, $guest, 409);
        $this->send('POST', '/requests', $this->message(), $guest, 409);
        $this->send('POST', "/requests/$request/cancel", [], $guest2, 404);
        $this->send('POST', "/requests/$request/cancel", [], $other['token'], 404);
        $this->send('POST', "/requests/$request/decision", [], $guest, 403);
        $this->command($request, $device, $generation, 'accept');
        $this->command($request, $device, $generation, 'start');
        $this->command($request, $device, $generation, 'complete', ['forged' => true], 422);
        $this->command($request, $device, $generation, 'complete', []);
        $this->command($request, $device, $generation, 'complete', [], 409);
        $this->send('POST', '/requests', $this->message(), $guest2, 429);
        $stored = $this->s->db->one('SELECT status, config FROM interactions WHERE id = ?', [$request]);
        self::assertSame('completed', $stored['status']);
        self::assertNull($stored['config']);
        self::assertSame(['requested','accepted','executing','completed'],
            array_column($this->s->db->all('SELECT status FROM transitions WHERE interaction_id = ? ORDER BY id', [$request]), 'status'));
        self::assertCount(2, $this->send('GET', "/links/$id/visits", [], $owner['token'])['visits']);
        self::assertEmpty($this->send('GET', '/guest/session', [], $guest2)['requests']);
    }

    public function testSingleUseIsConsumedOnlyAfterValidRequestAndNeverReplayed(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        [$id, $token] = $this->link($owner, $device, ['singleUse' => true]);
        $guest = $this->join($token);
        $this->send('POST', '/requests', $this->message(), $guest, 409);
        $generation = $this->online($device);
        $request = $this->send('POST', '/requests', $this->message(), $guest, 201);
        $this->command($request['id'], $device, $generation, 'decline');
        $this->send('POST', '/guest/access', compact('token'), status: 410);
        $this->send('POST', '/requests', $this->message(), $guest, 410);
        self::assertSame('used', $this->send('GET', '/links', [], $owner['token'])['links'][0]['state']);
    }

    public function testDisableAndEmergencyStopCannotResurrectOldWork(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $this->online($device);
        [$id, $token] = $this->link($owner, $device);
        $guest = $this->join($token);
        foreach ([false, true] as $enabled) {
            $this->send('PATCH', "/links/$id", compact('enabled'), $owner['token']);
        }
        $this->send('GET', '/guest/session', [], $guest, 410);
        $guest = $this->join($token);
        $this->send('POST', '/requests', $this->message(), $guest, 201);
        $stop = $this->send('POST', '/safety', ['action' => 'emergency_stop'], $device['token']);
        self::assertSame(['paused' => true, 'linksSuspended' => true, 'safetyRevision' => 1], $stop);
        $resume = $this->send('POST', '/safety', ['action' => 'resume', 'safetyRevision' => $stop['safetyRevision']], $owner['token']);
        $this->send('POST', '/guest/access', compact('token'), status: 403);
        $this->send('POST', '/safety', ['action' => 'enable_links', 'safetyRevision' => $resume['safetyRevision']], $owner['token']);
        $this->send('GET', '/guest/session', [], $guest, 410);
        self::assertSame('cancelled', $this->send('GET', '/activity', [], $owner['token'])['interactions'][0]['status']);
    }

    public function testDeviceRevocationAndPermissionChangesDuringExecution(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $generation = $this->online($device);
        [, $token] = $this->link($owner, $device);
        $guest = $this->join($token);
        $id = $this->send('POST', '/requests', $this->message(), $guest, 201)['id'];
        $this->command($id, $device, $generation, 'accept');
        $this->command($id, $device, $generation, 'start');
        $this->send('PATCH', '/devices/'.$device['id'], ['permissions' => [], 'label' => 'Laptop'], $owner['token']);
        $this->command($id, $device, $generation, 'complete', [], 409);
        $this->send('POST', '/requests', $this->message(), $guest, 403);
        $this->send('DELETE', '/devices/'.$device['id'], [], $owner['token']);
        $this->send('POST', '/requests', $this->message(), $guest, 401);
    }
}
