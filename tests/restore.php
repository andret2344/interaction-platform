<?php
declare(strict_types=1);

use YoursRemotely\Services;
use YoursRemotely\Support\{Config, Fault, Input, Json, Secrets};

// Private fixture for scripts/verify-restore. Synthetic credentials travel only over its pipes.
ini_set('zend.exception_ignore_args', '1');
if (PHP_SAPI !== 'cli' || $argc !== 3 || stream_isatty(STDOUT) || getenv('APP_ENV') !== 'test' ||
    getenv('MYSQL_DATABASE') !== 'yr_drill_restore' || getenv('MYSQL_HOST') !== 'localhost' ||
    !str_starts_with((string) getenv('YR_SQL_SOCKET'), '/tmp/yr-rehearse-') ||
    ini_get('pdo_mysql.default_socket') !== getenv('YR_SQL_SOCKET')) exit(2);
require $argv[1].'/backend/vendor/autoload.php';

function verify(bool $condition): void
{
    if (!$condition) throw new RuntimeException('Unexpected recovery result');
}

function rejected(callable $attempt, string $reason): void
{
    try {
        $attempt();
        throw new RuntimeException('Restored access was usable');
    } catch (Fault $fault) {
        verify($fault->error === $reason);
    }
}

const IP = '192.0.2.41';

function seed(Services $s): array
{
    verify($s->db->value('SELECT COUNT(*) FROM users') === 0);
    $users = [];
    foreach (['owner', 'friend', 'blocked', 'deleted', 'invited'] as $name) {
        $login = ['handle' => 'drill_'.$name, 'password' => Secrets::token('p')];
        $session = $s->accounts->register(new Input($login + ['displayName' => 'Sample']), IP);
        $users[$name] = $login + ['cookie' => $session['token']];
    }
    $owner = $s->auth->identify($users['owner']['cookie'], true);
    $friend = $s->auth->identify($users['friend']['cookie'], true);
    $s->accounts->update($owner, new Input([
        'displayName' => 'Sample', 'locale' => 'en', 'rewardsEnabled' => true, 'safetyRevision' => 0,
    ]));
    $s->rewards->manual($owner, new Input(['amount' => 3, 'label' => 'Sample', 'requestId' => Secrets::id()]));
    $kinds = ['message', 'task'];
    $device = $s->accounts->enroll(new Input([
        'handle' => $users['owner']['handle'], 'password' => $users['owner']['password'],
        'label' => 'Test desktop',
    ]), IP);
    $s->accounts->device($s->auth->identify($device['token']), $device['id'],
        new Input(['permissions' => $kinds, 'previousPermissions' => []]));
    $invitation = $s->connections->invite($owner, new Input(['handle' => $users['friend']['handle']]));
    $s->connections->respond($friend, $invitation['id'], new Input(['accept' => true]));
    $s->connections->invite($owner, new Input(['handle' => $users['invited']['handle']]));
    $s->codes->queue($friend->owner, Secrets::id().'@example.invalid', 'verify');
    $group = $s->shared->create($owner, new Input(['label'=>'Study']))['id'];
    $social = $s->invitations->create($owner, new Input(['kind'=>'group', 'groupId'=>$group, 'label'=>'Meet']));
    $socialToken = parse_url($social['url'], PHP_URL_FRAGMENT);
    $s->invitations->accept($friend, new Input(['token'=>$socialToken]), IP);
    $memberId = $s->db->value('SELECT id FROM group_members WHERE group_id = ? AND user_id = ?', [$group, $friend->owner]);
    $s->shared->grant($owner, $group, new Input([
        'deviceId'=>$device['id'], 'memberIds'=>[$memberId], 'permissions'=>['message'], 'delivery'=>'automatic',
        'expiresIn'=>600, 'safetyRevision'=>$s->life->safetyRevision($owner->owner),
    ]));
    $grant = $s->connections->grant($owner, $invitation['id'], new Input([
        'deviceId' => $device['id'], 'permissions' => $kinds, 'delivery' => 'automatic', 'allowFlows' => true, 'expiresIn' => 600,
        'safetyRevision' => $s->life->safetyRevision($owner->owner),
    ]));
    $saved = $s->flows->save($friend, new Input(['label' => 'Water break',
        'definition' => Json::decode(file_get_contents(dirname(__DIR__).'/contracts/examples/water-break.json'))]));
    $link = $s->links->create($owner, new Input([
        'label' => 'Sample', 'deviceId' => $device['id'], 'permissions' => ['message'],
        'delivery' => 'automatic', 'safetyRevision' => $s->life->safetyRevision($owner->owner),
        'singleUse' => false, 'pin' => (string) random_int(100000, 999999),
    ]));
    $url = parse_url($link['url'], PHP_URL_FRAGMENT);
    $second = $s->links->create($owner, new Input([
        'label' => 'Guest', 'deviceId' => $device['id'], 'permissions' => ['message'],
        'delivery' => 'automatic', 'safetyRevision' => $s->life->safetyRevision($owner->owner),
        'singleUse' => false, 'expiresIn' => 600,
    ]));
    $visit = $s->links->exchange(new Input(['token' => parse_url($second['url'], PHP_URL_FRAGMENT)]), IP);
    $handoff = $s->handoffs->guest($s->auth->identify($visit['token']), new Input([]), IP);
    $alias = $s->handoffs->redeem(new Input(['code'=>$handoff['code']]), IP)['token'];
    $desktop = $s->auth->identify($device['token']);
    $generation = $s->state->connect($desktop);
    $s->state->acknowledge($desktop, $generation);
    $run = $s->flows->start($friend, $saved['id'], new Input([
        'grantId' => $grant['id'], 'requestId' => Secrets::id(), 'revision' => $saved['revision'],
    ]));
    $request = $s->requests->send($s->auth->identify($visit['token']), new Input([
        'kind' => 'message', 'config' => ['text' => Secrets::id()], 'duration' => 60, 'requestId' => Secrets::id(),
    ]));
    foreach (['claim', 'start'] as $action) {
        $s->requests->decision($desktop, $request['id'], new Input(compact('generation', 'action')));
    }
    return compact('users', 'url', 'socialToken', 'alias') + [
        'account'=>$device['accountToken'],
        'device' => $device['token'], 'guest' => $visit['token'], 'request' => $request['id'], 'run' => $run['id'],
    ];
}

function change(Services $s, array $data): array
{
    $users = $data['users'];
    $owner = $s->auth->identify($users['owner']['cookie'], true);
    $s->accounts->delete($s->auth->identify($users['deleted']['cookie'], true),
        new Input(['password' => $users['deleted']['password']]));
    $s->connections->block($owner, new Input(['handle' => $users['blocked']['handle']]));
    $s->rewards->manual($owner, new Input(['amount' => 2, 'label' => 'Later', 'requestId' => Secrets::id()]));
    $next = Secrets::token('p');
    // Keep an active receiver and guest for the separate restore quarantine to retire.
    $s->accounts->changePassword($owner, new Input([
        'password' => $users['owner']['password'], 'newPassword' => $next, 'keepDesktops' => true,
        'expectedDeviceIds' => [$s->auth->identify($data['device'])->id],
    ]));
    return $data + ['next' => $next];
}

function checkRestored(Services $s, array $data): void
{
    $users = $data['users'];
    foreach ($users as $user) {
        rejected(fn () => $s->auth->identify($user['cookie'], true), 'unauthorized');
    }
    foreach (['guest', 'device', 'account', 'alias'] as $kind) {
        rejected(fn () => $s->auth->identify($data[$kind]), 'unauthorized');
    }
    rejected(fn () => $s->invitations->preview(new Input(['token'=>$data['socialToken']]), IP), 'link_revoked');
    rejected(fn () => $s->links->exchange(new Input(['token' => $data['url']]), IP), 'invalid_link');
    $login = fn (string $handle, string $password) => $s->accounts->login(new Input(compact('handle', 'password')), IP);
    foreach (['deleted', 'owner'] as $name) {
        rejected(fn () => $login($users[$name]['handle'], $users[$name]['password']), 'invalid_credentials');
    }
    $token = $login($users['owner']['handle'], $data['next'])['token'];
    $owner = $s->auth->identify($token, true);
    $profile = $s->accounts->profile($owner);
    verify($profile['paused'] && $profile['linksSuspended'] && !$profile['rewardsEnabled']);
    verify($profile['devices'][0]['permissions'] === [] && !$profile['devices'][0]['online']);
    $directory = $s->connections->list($owner);
    verify(array_column($directory['blocked'], 'handle') === [$users['blocked']['handle']]);
    verify(array_column($directory['connections'], 'handle') === [$users['friend']['handle']]);
    verify($directory['connections'][0]['grants'] === []);
    verify($s->shared->list($owner)['groups'][0]['grants'] === []);
    verify($s->db->value('SELECT COUNT(*) FROM desktop_accounts') === 0);
    verify($s->db->value('SELECT COUNT(*) FROM account_codes') === 0);
    verify($s->rewards->summary($owner)['balance'] === 5);
    verify($s->flows->details($owner, $data['run'])['status'] === 'cancelled');
    $history = $s->history->detail($owner, $data['request']);
    verify(array_column($history['timeline'], 'status') === ['requested', 'accepted', 'executing', 'cancelled']);
    verify($history['interaction']['reason'] === 'service_restored');
    verify($s->db->value('SELECT COUNT(*) FROM interactions WHERE config IS NOT NULL') === 0);
    verify($s->db->value('SELECT COUNT(*) FROM open_links WHERE pin_hash IS NOT NULL') === 0);
    verify($s->db->value('SELECT COUNT(*) FROM flow_permissions') === 0);
    verify($s->db->value('SELECT COUNT(*) FROM flow_origins') === 0);
    verify($s->db->value('SELECT COUNT(*) FROM flows') === 1);
}

try {
    $service = new Services(Config::load());
    verify($service->db->value('SELECT @@socket') === getenv('YR_SQL_SOCKET'));
    if ($argv[2] === 'seed') echo Json::encode(seed($service));
    elseif ($argv[2] === 'change') echo Json::encode(change($service, Json::decode(stream_get_contents(STDIN))));
    elseif ($argv[2] === 'verify') checkRestored($service, Json::decode(stream_get_contents(STDIN)));
    else exit(2);
} catch (Throwable $e) {
    fwrite(STDERR, 'Fixture stopped at '.basename($e->getFile()).':'.$e->getLine()."\n");
    exit(1);
}
