<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Support\Secrets;

final class ConnectionTest extends ApiCase
{
    private function contacts(array $user): array
    {
        return $this->send('GET', '/connections', [], $user['token']);
    }

    public function testInvitationPrivacyConsentAndMultipleIndependentGrants(): void
    {
        $a = $this->member();
        $b = $this->member();
        $other = $this->member();
        $device = $this->enroll($a);
        $gen = $this->online($device);
        $second = $this->enroll($a, ['message','task']);
        $this->send('POST', '/connections', ['handle' => $a['handle']], $a['token'], 404);
        $id = $this->send('POST', '/connections', ['handle' => $b['handle']], $a['token'], 201)['id'];
        $pending = $this->contacts($b)['connections'][0];
        self::assertSame('received', $pending['status']);
        self::assertFalse($pending['online']);
        self::assertSame([], $pending['grants']);
        $grant = ['delivery' => 'automatic', 'deviceId' => $device['id'], 'permissions' => ['message'], 'expiresIn' => 1000, 'safetyRevision' => 0];
        $this->send('PUT', "/connections/$id/permission", $grant, $a['token'], 403);
        $this->send('PATCH', "/connections/$id", ['accept' => true], $a['token'], 403);
        $this->send('PATCH', "/connections/$id", ['accept' => true], $other['token'], 404);
        $this->send('PATCH', "/connections/$id", ['accept' => false], $b['token']);
        self::assertSame([], $this->contacts($a)['connections']);

        $id = $this->friends($b, $a);
        self::assertTrue($this->contacts($b)['connections'][0]['online']);
        self::assertSame([], $this->contacts($a)['connections'][0]['grants']);
        $this->send('POST', '/connections', ['handle' => $b['handle']], $a['token'], 409);
        $this->send('PUT', "/connections/$id/permission", $grant, $b['token'], 404);
        $this->send('PUT', "/connections/$id/permission", ['permissions' => ['task']] + $grant, $a['token'], 403);
        $this->send('PUT', "/connections/$id/permission", $grant, $other['token'], 404);
        $this->send('PUT', "/connections/$id/permission", ['expiresIn' => 0] + $grant, $a['token'], 422);
        $one = $this->grant($id, $a, $device);
        $two = $this->grant($id, $a, $second, ['task']);
        $scopes = $this->contacts($b)['connections'][0]['grants'];
        self::assertCount(2, $scopes);
        self::assertSame(['send', 'send'], array_column($scopes, 'direction'));
        self::assertSame([], $this->contacts($other)['connections']);
        foreach ([$a, $other] as $stranger) {
            $this->send('POST', '/requests', $this->message(['grantId' => $one]), $stranger['token'], 403);
        }
        $this->send('DELETE', "/permissions/$one", [], $other['token'], 404);
        $request = $this->send('POST', '/requests', $this->message(['grantId' => $one]), $b['token'], 201);
        $snapshot = $this->s->state->snapshot($this->s->auth->identify($device['token']), $gen);
        self::assertSame($one, $snapshot['requests'][0]['grantId']);
        self::assertSame($b['handle'], $snapshot['grants'][0]['sender']);
        self::assertSame('member', $snapshot['grants'][0]['source']);
        $this->command($request['id'], $device, $gen, 'claim');
        $this->command($request['id'], $device, $gen, 'start');
        $this->send('PATCH', '/devices/'.$device['id'], ['label' => 'Home', 'permissions' => ['message']], $a['token']);
        self::assertSame('executing', $this->s->state->snapshot($this->s->auth->identify($device['token']), $gen)['requests'][0]['status']);
        $replacement = $this->grant($id, $a, $device);
        self::assertNotSame($one, $replacement);
        $this->command($request['id'], $device, $gen, 'complete', [], 409);
        $this->send('POST', '/requests', $this->message(['grantId' => $one]), $b['token'], 403);
        $this->send('DELETE', "/permissions/$two", [], $b['token']);
        self::assertCount(1, $this->contacts($a)['connections'][0]['grants']);
        $running = $this->send('POST', '/requests', $this->message(['grantId' => $replacement]), $b['token'], 201);
        $this->s->db->execute('UPDATE permissions SET expires_at = ? WHERE id = ?', [time() - 1, $replacement]);
        $this->command($running['id'], $device, $gen, 'claim', null, 410);
        $this->send('POST', '/requests', $this->message(['grantId' => $replacement]), $b['token'], 410);
        self::assertSame([], $this->s->state->snapshot($this->s->auth->identify($device['token']), $gen)['requests']);
        self::assertSame([], $this->contacts($a)['connections'][0]['grants']);
    }

    public function testDelayedGrantCannotRestoreRevokedPermissions(): void
    {
        $owner = $this->member();
        $friend = $this->member();
        $auth = $owner['token'];
        $device = $this->enroll($owner, ['message', 'task']);
        $connection = $this->friends($owner, $friend);
        $path = "/connections/$connection/permission";
        $fields = ['delivery' => 'automatic', 'deviceId' => $device['id'], 'permissions' => ['message', 'task'], 'expiresIn' => 600];
        $this->send('PUT', $path, $fields, $auth, 422);
        $edit = $fields + ['safetyRevision' => $this->safetyVersion($auth, '/connections')];
        $id = $this->send('PUT', $path, $edit, $auth)['id'];
        $this->send('PUT', $path, $edit, $auth, 409);
        $edit['safetyRevision'] = $this->safetyVersion($auth, '/connections');
        $this->send('DELETE', "/permissions/$id", [], $friend['token']);
        self::assertSame('safety_changed', $this->send('PUT', $path, $edit, $auth, 409)['error']);
        self::assertSame([], $this->contacts($owner)['connections'][0]['grants']);
        $this->grant($connection, $owner, $device, $fields['permissions']);
        $edit['safetyRevision'] = $this->safetyVersion($auth, '/connections');
        $devicePath = '/devices/'.$device['id'];
        $this->send('PATCH', $devicePath, ['label' => 'Home', 'permissions' => ['message']], $auth);
        $this->send('PATCH', $devicePath, ['previousPermissions' => ['message'], 'permissions' => $fields['permissions']], $device['token']);
        $this->send('PUT', $path, $edit, $auth, 409);
        self::assertSame(['message'], $this->contacts($owner)['connections'][0]['grants'][0]['permissions']);
        $edit['safetyRevision'] = $this->safetyVersion($auth, '/connections');
        $this->send('POST', '/safety', ['action' => 'emergency_stop'], $auth);
        $this->send('PUT', $path, $edit, $auth, 409);
    }

    public function testBlockingSeversBothDirectionsAndUnblockingNeverRestores(): void
    {
        $a = $this->member();
        $b = $this->member();
        $id = $this->friends($a, $b);
        $da = $this->enroll($a);
        $db = $this->enroll($b);
        $this->online($da);
        $this->online($db);
        $first = $this->grant($id, $a, $da);
        $second = $this->grant($id, $b, $db);
        $this->send('POST', '/requests', $this->message(['grantId' => $first]), $b['token'], 201);
        $this->send('POST', '/requests', $this->message(['grantId' => $second]), $a['token'], 201);
        $this->send('POST', '/blocks', ['handle' => $a['handle']], $b['token'], 201);
        self::assertSame([], $this->contacts($a)['connections']);
        self::assertSame([], $this->contacts($a)['blocked']);
        self::assertSame($a['id'], $this->contacts($b)['blocked'][0]['id']);
        $activity = $this->send('GET', '/activity', [], $a['token']);
        self::assertSame(['cancelled','cancelled'], array_column($activity['interactions'], 'status'));
        $this->send('POST', '/connections', ['handle' => $b['handle']], $a['token'], 404);
        $this->send('POST', '/connections', ['handle' => $a['handle']], $b['token'], 404);
        $this->send('DELETE', '/blocks/'.$b['id'], [], $a['token'], 404);
        $this->send('DELETE', '/blocks/'.$a['id'], [], $b['token']);
        self::assertSame([], $this->contacts($b)['connections']);
        $this->send('POST', '/requests', $this->message(['grantId' => $first]), $b['token'], 403);
        $fresh = $this->friends($a, $b);
        $this->send('DELETE', "/connections/$fresh", [], $b['token']);
        self::assertSame([], $this->contacts($a)['connections']);
    }

    public function testGroupMembershipIsolationAndAtomicFanout(): void
    {
        $a = $this->member();
        $b = $this->member();
        $c = $this->member();
        $ab = $this->friends($a, $b);
        $ac = $this->friends($a, $c);
        $bc = $this->friends($b, $c);
        $db = $this->enroll($b);
        $dc = $this->enroll($c);
        $this->online($db);
        $one = $this->grant($ab, $b, $db);
        $two = $this->grant($ac, $c, $dc);
        $other = $this->grant($bc, $c, $dc);
        $form = ['label' => 'Game night', 'connectionIds' => [$ab, $ac]];
        $this->send('POST', '/groups', ['connectionIds' => [$ab, $bc]] + $form, $a['token'], 403);
        $this->send('POST', '/groups', ['connectionIds' => array_fill(0, 6, $ab)] + $form, $a['token'], 422);
        $this->send('POST', '/groups', ['connectionIds' => [$ab, $ab]] + $form, $a['token'], 422);
        $id = $this->send('POST', '/groups', $form, $a['token'], 201)['id'];
        self::assertSame([], $this->contacts($b)['groups']);
        self::assertCount(1, $this->contacts($a)['groups']);
        $this->send('DELETE', "/groups/$id", [], $c['token'], 404);
        $this->send('PUT', "/groups/$id", $form, $c['token'], 404);
        $this->send('PUT', "/groups/$id", ['label' => 'Friends'] + $form, $a['token']);
        $path = "/groups/$id/requests";
        $batch = $this->message(['grantIds' => [$one, $two]]);
        $this->send('POST', $path, $batch, $c['token'], 404);
        $this->send('POST', $path, ['grantIds' => [$one, $other]] + $batch, $a['token'], 403);
        $this->send('POST', $path, $batch, $a['token'], 409);
        self::assertSame([], $this->send('GET', '/activity', [], $b['token'])['interactions']);
        $this->online($dc);
        $result = $this->send('POST', $path, $batch, $a['token'], 201);
        self::assertCount(2, $result['requests']);
        self::assertSame([$ab, $ac], array_column($result['requests'], 'connectionId'));
        $this->send('POST', $path, ['requestId' => Secrets::id()] + $batch, $a['token'], 429);
        $this->send('DELETE', "/connections/$ab", [], $b['token']);
        self::assertSame([$ac], $this->contacts($a)['groups'][0]['connectionIds']);
        $this->send('DELETE', "/groups/$id", [], $a['token']);
        self::assertSame([], $this->contacts($a)['groups']);
    }
}
