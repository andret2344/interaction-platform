<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Maintenance\RestoreQuarantine;
use YoursRemotely\Support\{Fault, Input, Json, Secrets};

final class FlowTest extends ApiCase
{
    private array $sender;
    private array $receiver;
    private array $device;
    private string $generation;
    private string $connection;
    private string $grantId;
    private array $all = ['overlay','message','task','reaction','quiz','choice'];

    protected function setUp(): void
    {
        parent::setUp();
        $this->sender = $this->member();
        $this->receiver = $this->member();
        $this->device = $this->enroll($this->receiver, $this->all);
        $this->connection = $this->friends($this->sender, $this->receiver);
        $this->generation = $this->online($this->device);
        $this->permit();
    }

    private function permit(bool $flows = true, ?array $permissions = null): void
    {
        $this->grantId = $this->send('PUT', "/connections/$this->connection/permission", [
            'delivery' => 'automatic',
            'deviceId' => $this->device['id'], 'permissions' => $permissions ?? $this->all, 'expiresIn' => 3600,
            'allowFlows' => $flows, 'safetyRevision' => $this->safetyVersion($this->receiver['token'], '/connections'),
        ], $this->receiver['token'])['id'];
    }

    private function save(string $name = 'water-break', ?array $definition = null): array
    {
        $definition ??= Json::decode(file_get_contents(dirname(__DIR__, 2).'/contracts/examples/'.$name.'.json'));
        return $this->send('POST', '/flows', ['label' => 'Test scenario', 'definition' => $definition], $this->sender['token'], 201);
    }

    private function start(array $flow, int $status = 201, ?string $requestId = null, ?string $token = null): array
    {
        return $this->send('POST', '/flows/'.$flow['id'].'/run', [
            'grantId' => $this->grantId, 'requestId' => $requestId ?? Secrets::id(), 'revision' => $flow['revision'],
        ], $token ?? $this->sender['token'], $status);
    }

    private function read(string $id, ?string $token = null): array
    {
        return $this->send('GET', '/flow-runs/'.$id, [], $token ?? $this->sender['token']);
    }

    /** Move only the scheduler deadline forward. All grant, device and request checks still execute. */
    private function tick(string $id): array
    {
        $this->s->db->execute('UPDATE flow_runs SET wake_at = ? WHERE id = ?', [time(), $id]);
        $this->s->runner->tick();
        return $this->read($id);
    }

    private function outstanding(): array
    {
        return $this->s->state->snapshot($this->s->auth->identify($this->device['token']), $this->generation)['requests'];
    }

    private function complete(string $id, array $result = []): void
    {
        foreach (['claim','start','complete'] as $action) {
            $this->command($id, $this->device, $this->generation, $action, $action === 'complete' ? $result : null);
        }
    }

    public function testRecoveryRetiresOldAccessAndScrubsWaitingWork(): void
    {
        $owner = $this->receiver['id'];
        $session = $this->receiver['token'];
        $flow = $this->save();
        $run = $this->start($flow)['id'];
        self::assertTrue($this->tick($run)['waiting']);
        $url = $this->send('POST', '/links', [
            'delivery' => 'automatic', 'safetyRevision' => $this->safetyVersion($session),
            'deviceId' => $this->device['id'], 'permissions' => ['message'], 'label' => 'Test',
            'singleUse' => false, 'pin' => '3628', 'expiresIn' => 600,
        ], $session, 201)['url'];
        $access = ['token' => parse_url($url, PHP_URL_FRAGMENT), 'pin' => '3628'];
        $guest = $this->send('POST', '/guest/access', $access, status: 201)['token'];
        $request = $this->send('POST', '/requests', $this->message(), $guest, 201)['id'];
        foreach (['claim', 'start'] as $action) $this->command($request, $this->device, $this->generation, $action);
        $credentials = [$session, $this->device['token'], $guest];
        $tickets = array_map(fn ($token) => $this->send('POST', '/socket/ticket', str_starts_with($token, 'd_') ? ['protocol' => 2] : [], $token)['ticket'], $credentials);
        $db = $this->s->db;
        $recovery = new RestoreQuarantine($db);
        self::assertGreaterThanOrEqual(2, $recovery->pending()['interactions']);
        $version = $this->safetyVersion($session);
        $recovery->withdraw($owner);
        $recovery->withdraw($owner);
        self::assertSame($version + 1, $this->s->life->safetyRevision($owner));
        self::assertSame(1, $db->value("SELECT COUNT(*) FROM audit WHERE owner_id = ? AND event = 'service_restored'", [$owner]));
        foreach ($credentials as $token) $this->send('POST', '/socket/ticket', [], $token, 401);
        $this->send('GET', '/me', [], $this->device['accountToken'], 401);
        self::assertSame(0, $db->value('SELECT COUNT(*) FROM desktop_accounts WHERE device_id = ?', [$this->device['id']]));
        foreach ($tickets as $ticket) {
            try {
                $this->s->auth->redeem($ticket);
                self::fail('A restored ticket became usable');
            } catch (Fault $fault) {
                self::assertContains($fault->error, ['unauthorized', 'link_revoked', 'bad_ticket']);
            }
        }
        $this->send('POST', '/guest/access', $access, status: 404);
        $this->s->runner->tick();
        self::assertSame('cancelled', $this->read($run)['status']);
        self::assertSame('service_restored', $this->read($run)['reason']);
        self::assertNull($db->value("SELECT JSON_EXTRACT(definition, '$.graph') FROM flow_runs WHERE id = ?", [$run]));
        self::assertSame(2, $db->value("SELECT COUNT(*) FROM interactions WHERE owner_id = ? AND status = 'cancelled'
            AND config IS NULL AND reason = 'service_restored'", [$owner]));
        self::assertSame(0, $db->value('SELECT COUNT(*) FROM permissions WHERE owner_id = ?', [$owner]));
        self::assertNull($db->value('SELECT pin_hash FROM open_links WHERE owner_id = ?', [$owner]));
        $old = $db->one('SELECT generation, live_until, expires_at, permissions FROM devices WHERE owner_id = ?', [$owner]);
        self::assertNull($old['generation']);
        self::assertSame(0, $old['live_until']);
        self::assertLessThanOrEqual(time(), $old['expires_at']);
        self::assertSame([], Json::decode($old['permissions']));

        $login = $this->s->accounts->login(new Input([
            'handle' => $this->receiver['handle'], 'password' => $this->receiver['password'],
        ]), $this->ip);
        $fresh = $this->send('GET', '/me', [], $login['token']);
        self::assertTrue($fresh['paused']);
        self::assertTrue($fresh['linksSuspended']);
        self::assertSame('revoked', $this->send('GET', '/links', [], $login['token'])['links'][0]['state']);
        self::assertSame('cancelled', $this->send('GET', "/activity/$request", [], $login['token'])['interaction']['status']);
    }

    public function testIsolationExplicitFlowOptInReplayAndLiveEditSnapshot(): void
    {
        $stranger = $this->member()['token'];
        $flow = $this->save();
        $url = '/flows/'.$flow['id'];
        $this->send('GET', $url, [], $stranger, 404);
        $this->send('DELETE', $url, [], $stranger, 404);
        $this->start($flow, 404, token: $stranger);
        $this->permit(false);
        $this->start($flow, 403);
        $this->permit(true, ['message']);
        $this->start($flow, 403);
        $this->permit();
        $key = Secrets::id();
        $id = $this->start($flow, requestId: $key)['id'];
        self::assertSame('duplicate_request', $this->start($flow, 409, $key)['error']);
        self::assertSame('busy', $this->start($flow, 409)['error']);
        $this->send('GET', "/flow-runs/$id", [], $stranger, 404);
        $this->send('POST', "/flow-runs/$id/stop", [], $stranger, 404);
        $this->send('DELETE', $url, [], $this->sender['token'], 409);
        $other = $this->read($id, $this->receiver['token']);
        self::assertFalse($other['armed']); // Manual launches can have zero executed steps too.
        self::assertNull($other['label']);
        self::assertNull($other['events'][0]['nodeId']);
        $body = ['label' => 'Edited scenario', 'definition' => $flow['definition'], 'revision' => $flow['revision']];
        $body['definition']['nodes'][1]['interaction']['config']['text'] = 'Different task';
        $this->send('PUT', $url, $body, $stranger, 404);
        $this->send('PUT', $url, $body, $this->sender['token']);
        $this->send('PUT', $url, $body, $this->sender['token'], 409);
        self::assertSame('flow_changed', $this->start($flow, 409)['error']);
        self::assertTrue($this->tick($id)['waiting']);
        $item = $this->outstanding()[0];
        self::assertSame($id, $item['runId']);
        self::assertSame($flow['definition']['nodes'][1]['interaction']['config'], $item['config']);
        $this->command($item['id'], $this->device, $this->generation, 'reject');
        self::assertSame('cancelled', $this->tick($id)['status']);
        self::assertSame([], $this->outstanding());
        self::assertArrayNotHasKey('graph', Json::decode($this->s->db->value('SELECT definition FROM flow_runs WHERE id = ?', [$id])));
        $this->send('DELETE', $url, [], $this->sender['token']);
        $this->send('GET', "/flow-runs/$id", [], $this->sender['token'], 404);
    }

    public function testBothQuizBranchesAndWaitForCompletion(): void
    {
        $flow = $this->save('quiz-break');
        foreach ([1 => 'reaction', 0 => 'message'] as $answer => $kind) {
            $id = $this->start($flow)['id'];
            self::assertSame('question', $this->tick($id)['nodeId']);
            $quiz = $this->outstanding()[0];
            $this->tick($id);
            self::assertCount(1, $this->outstanding());
            $this->complete($quiz['id'], ['index' => $answer]);
            $state = $this->tick($id);
            self::assertContains($answer ? 'yes' : 'no', array_column($state['events'], 'event'));
            $next = $this->outstanding()[0];
            self::assertSame($kind, $next['kind']);
            $this->complete($next['id']);
            self::assertSame('completed', $this->tick($id)['status']);
            self::assertSame('completed', $this->tick($id)['status']);
            self::assertSame([], $this->outstanding());
        }
    }

    public function testArmedTaskOnlySeesFutureManualCompletionAndRunsOnce(): void
    {
        $task = fn () => $this->send('POST', '/requests', $this->message([
            'grantId' => $this->grantId, 'kind' => 'task', 'config' => ['text' => 'Stretch'],
        ]), $this->sender['token'], 201);
        $before = $task();
        $id = $this->start($this->save('task-cheer'))['id'];
        // An armed trigger is a durable state, even before the first tick or after a polling deadline.
        self::assertTrue($this->read($id)['armed']);
        $this->s->db->execute('UPDATE flow_runs SET wake_at = ? WHERE id = ?', [time()-4, $id]);
        self::assertTrue($this->send('GET', '/flow-runs', [], $this->receiver['token'])['runs'][0]['armed']);
        $this->complete($before['id']);
        self::assertSame(0, $this->tick($id)['steps']);
        self::assertSame([], $this->outstanding());
        $after = $task();
        self::assertSame(0, $this->tick($id)['steps']);
        $this->complete($after['id']);
        $triggered = $this->tick($id);
        self::assertFalse($triggered['armed']);
        $events = $triggered['events'];
        self::assertSame(['armed','task_completed','random_delay'], array_column($events, 'event'));
        self::assertGreaterThanOrEqual(2, $events[2]['seconds']);
        self::assertLessThanOrEqual(6, $events[2]['seconds']);
        self::assertSame([], $this->outstanding());
        $this->tick($id);
        $cheer = $this->outstanding()[0];
        self::assertSame('reaction', $cheer['kind']);
        self::assertSame('scatter', $cheer['config']['motion']);
        $this->complete($cheer['id']);
        self::assertSame('completed', $this->tick($id)['status']);
        $this->tick($id);
        self::assertSame([], $this->outstanding());
        self::assertSame(1, $this->s->db->value('SELECT COUNT(*) FROM interactions WHERE run_id = ?', [$id]));
    }

    public function testSurpriseRequiresBothConfiguredPathsAndRunsExactlyOneSavedAction(): void
    {
        $flow = $this->save('surprise');
        self::assertSame(['reaction', 'overlay'], $flow['required']);
        $this->permit(true, ['reaction']);
        $this->start($flow, 403);
        $this->permit(false, $flow['required']);
        $this->start($flow, 403);
        $this->permit(true, $flow['required']);
        $id = $this->start($flow)['id'];
        $tick = $this->tick($id);
        $events = array_column($tick['events'], 'event');
        self::assertContains($events[1], ['yes','no']);
        self::assertCount(1, $this->outstanding());
        $action = $this->outstanding()[0];
        $chosen = $flow['definition']['nodes'][$events[1] === 'yes' ? 2 : 3]['interaction'];
        self::assertSame($chosen['kind'], $action['kind']);
        self::assertEquals($chosen['config'], $action['config']);
        self::assertSame($chosen['duration'], $action['duration']);
        self::assertFalse($action['randomized']);
        self::assertSame($id, $action['runId']);
        $this->complete($action['id']);
        self::assertSame('completed', $this->tick($id)['status']);
        self::assertSame([], $this->outstanding());
        self::assertSame(1, $this->s->db->value('SELECT COUNT(*) FROM interactions WHERE run_id = ?', [$id]));
    }

    private function anotherSenderSession(): array
    {
        $response = $this->call('POST', '/auth/login', [
            'handle' => $this->sender['handle'], 'password' => $this->sender['password'],
        ]);
        self::assertSame(200, $response->getStatusCode());
        $token = $response->headers->getCookies()[0]->getValue();
        return [$token, $this->send('GET', '/me', [], $token)['sessionId']];
    }

    public function testRemoteRevocationStopsTheLaunchingSessionDuringExecutionOnly(): void
    {
        $flow = $this->save();
        [$origin, $session] = $this->anotherSenderSession();
        [$unrelated] = $this->anotherSenderSession();
        $id = $this->start($flow, token: $origin)['id'];
        $this->tick($id);
        $request = $this->outstanding()[0]['id'];
        $this->command($request, $this->device, $this->generation, 'claim');
        $this->command($request, $this->device, $this->generation, 'start');
        $this->send('POST', '/auth/logout', [], $unrelated);
        self::assertSame('executing', $this->outstanding()[0]['status']);
        self::assertSame('running', $this->read($id)['status']);

        $this->send('DELETE', '/sessions/'.$session, [], $this->sender['token']);
        self::assertSame([], $this->outstanding());
        self::assertSame('session_revoked', $this->read($id)['reason']);
        $this->command($request, $this->device, $this->generation, 'complete', [], 409);
        self::assertSame('cancelled', $this->tick($id)['status']);
        self::assertNull($this->s->db->value('SELECT config FROM interactions WHERE id = ?', [$request]));
        self::assertSame(0, $this->s->db->value('SELECT COUNT(*) FROM flow_origins WHERE run_id = ?', [$id]));
        self::assertSame([], $this->outstanding());
    }

    public function testLogoutDuringDelayAndPasswordChangeWhileArmedCancelFutureSteps(): void
    {
        [$origin] = $this->anotherSenderSession();
        $id = $this->start($this->save(), token: $origin)['id'];
        $this->tick($id);
        $this->complete($this->outstanding()[0]['id']);
        self::assertContains('delay', array_column($this->tick($id)['events'], 'event'));
        $this->send('POST', '/auth/logout', [], $origin);
        self::assertSame('session_revoked', $this->read($id)['reason']);
        self::assertSame('cancelled', $this->tick($id)['status']);
        self::assertSame([], $this->outstanding());

        $armed = $this->start($this->save('task-cheer'))['id'];
        self::assertTrue($this->read($armed)['armed']);
        $this->send('PATCH', '/me/password', [
            'password'=>$this->sender['password'], 'newPassword'=>Secrets::token('p'),
            // Even the opt-out must retire work started by the browser.
            'keepDesktops'=>true, 'expectedDeviceIds'=>[],
        ], $this->sender['token']);
        $result = $this->read($armed, $this->receiver['token']);
        self::assertSame('cancelled', $result['status']);
        self::assertSame('session_revoked', $result['reason']);
        self::assertFalse($result['armed']);
        self::assertSame([], $this->outstanding());
    }

    public function testSessionExpiryCapsTheRunAndAnAbsentSessionCannotLaunchANewStep(): void
    {
        [$origin, $session] = $this->anotherSenderSession();
        $deadline = time() + 40;
        $this->s->db->execute('UPDATE sessions SET expires_at = ? WHERE id = ?', [$deadline, $session]);
        $flow = $this->save();
        $run = $this->start($flow, token: $origin);
        self::assertSame($deadline, $run['expiresAt']);
        $this->tick($run['id']);
        self::assertSame($deadline, $this->outstanding()[0]['authorizedUntil']);
        $this->send('POST', '/flow-runs/'.$run['id'].'/stop', [], $origin);
        $id = $this->start($flow, token: $origin)['id'];
        $this->s->db->execute('DELETE FROM sessions WHERE id = ?', [$session]);
        self::assertSame('session_revoked', $this->tick($id)['reason']);
        self::assertSame([], $this->outstanding());
    }

    public function testStopDelayDisconnectRevokeEmergencyAndNoReplay(): void
    {
        $flow = $this->save();
        $id = $this->start($flow)['id'];
        $this->tick($id);
        $this->complete($this->outstanding()[0]['id']);
        $delayed = $this->tick($id);
        self::assertSame(['started','requested','task_completed','delay'], array_column($delayed['events'], 'event'));
        $this->send('POST', "/flow-runs/$id/stop", [], $this->receiver['token']);
        self::assertSame('cancelled', $this->tick($id)['status']);
        self::assertSame([], $this->outstanding());
        $id = $this->start($flow)['id'];
        $this->tick($id);
        $this->send('POST', "/flow-runs/$id/stop", [], $this->sender['token']);
        self::assertSame([], $this->outstanding());
        $id = $this->start($flow)['id'];
        $this->s->life->disconnect($this->device['id'], $this->generation);
        $this->generation = $this->online($this->device);
        self::assertSame('cancelled', $this->tick($id)['status']);
        self::assertSame([], $this->outstanding());
        $id = $this->start($flow)['id'];
        $this->send('DELETE', '/permissions/'.$this->grantId, [], $this->receiver['token']);
        self::assertSame('permission_revoked', $this->tick($id)['reason']);
        $this->permit();
        $id = $this->start($flow)['id'];
        $this->tick($id);
        $stop = $this->send('POST', '/safety', ['action' => 'emergency_stop'], $this->receiver['token']);
        $this->send('POST', '/safety', ['action' => 'resume', 'safetyRevision' => $stop['safetyRevision']], $this->receiver['token']);
        self::assertSame('emergency_stop', $this->tick($id)['reason']);
        self::assertSame([], $this->outstanding());
    }

    public function testExpiryAndPermissionWithdrawalBeforeTaskEvent(): void
    {
        $flow = $this->save('task-cheer');
        $id = $this->start($flow)['id'];
        $this->s->db->execute('UPDATE flow_runs SET created_at = ? WHERE id = ?', [time()-601, $id]);
        $ended = $this->tick($id);
        self::assertSame('expired', $ended['status']);
        self::assertFalse($ended['armed']);
        $second = $this->start($flow)['id'];
        $this->send('DELETE', '/permissions/'.$this->grantId, [], $this->receiver['token']);
        self::assertSame('permission_revoked', $this->tick($second)['reason']);
        self::assertSame([], $this->outstanding());
    }
}
