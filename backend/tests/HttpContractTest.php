<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Support\{Json, Secrets};

final class HttpContractTest extends ApiCase
{
    private function operations(): array
    {
        $operations = [];
        foreach (HttpContract::document()->paths as $path => $methods) {
            foreach ($methods as $method => $operation) {
                $operations[strtoupper($method).' '.$path] = $operation;
            }
        }
        return $operations;
    }

    public function testServerRoutesAndAllowedPrincipalsMatchEveryOperation(): void
    {
        $server = file_get_contents(dirname(__DIR__).'/src/Http/Api.php');
        preg_match_all("~->route\\('([A-Z]+)', '([^']+)', '([^']*)'~", $server, $matches, PREG_SET_ORDER);
        $documented = $this->operations();
        self::assertCount(count($documented), $matches);
        foreach ($matches as [, $method, $path, $roles]) {
            $key = "$method $path";
            self::assertArrayHasKey($key, $documented);
            $operation = $documented[$key];
            $declared = array_map(fn ($entry) => array_key_first((array) $entry), $operation->security);
            $expected = $path === '/auth/session' ? [null, 'member'] : ($roles === '' ? [] : explode(' ', $roles));
            self::assertSame($expected, $declared, $key);
            self::assertSame($method !== 'GET', isset($operation->requestBody), $key);
            $headers = array_map(fn ($header) => $header->{'$ref'}, $operation->parameters);
            self::assertSame($method !== 'GET', in_array('#/components/parameters/client', $headers, true), $key);
        }
    }

    public function testAllLocalizedExamplesAndMalformedMessages(): void
    {
        $base = dirname(__DIR__, 2).'/contracts/';
        $catalog = json_decode(file_get_contents($base.'catalog.v1.json'), false, 32, JSON_THROW_ON_ERROR);
        foreach ($catalog->interactions as $kind => $module) {
            foreach ($module->examples as $locale => $config) {
                $body = (object) ['kind' => $kind, 'duration' => $module->duration->default, 'config' => $config];
                HttpContract::shape('Interaction', $body, "$kind $locale");
                $body->duration = $module->duration->max + 1;
                HttpContract::shape('Interaction', $body, "$kind duration", false);
                $body->duration = $module->duration->default;
                $body->config->extra = 1;
                HttpContract::shape('Interaction', $body, "$kind config", false);
            }
        }
        foreach (glob($base.'examples/*.json') as $path) {
            HttpContract::shape('FlowDefinition', json_decode(file_get_contents($path)), basename($path));
        }
        HttpContract::shape('SafetyCommand', (object) ['action'=>'resume'], 'Missing revision', false);
        HttpContract::shape('DeviceResult', (object) ['awarded'=>10], 'Forged points', false);
    }

    public function testEveryPublishedOperationWithRealServiceData(): void
    {
        HttpContract::beginCoverage();
        $this->send('GET', '/health');
        $this->send('GET', '/auth/session');
        $desk = $this->desktopMember();
        $email = Secrets::id().'@example.invalid';
        $this->send('GET', '/me/email', [], $desk['device']['token']);
        $this->send('POST', '/me/email', ['email'=>$email, 'password'=>$desk['password']], $desk['device']['token']);
        $this->send('POST', '/me/email/verify', ['code'=>$this->mailCode($email, 'verify')], $desk['token']);
        $this->send('POST', '/auth/logout-all', ['password'=>$desk['password']], $desk['device']['token']);
        $this->send('POST', '/auth/recover', compact('email'));
        $this->send('POST', '/auth/reset', ['email'=>$email, 'code'=>$this->mailCode($email, 'reset'), 'newPassword'=>Secrets::token('p')]);
        $alex = $this->member();
        $sam = $this->member();
        $a = $alex['token'];
        $s = $sam['token'];
        $this->send('GET', '/auth/session', [], $a);
        $login = $this->call('POST', '/auth/login', ['handle' => $alex['handle'], 'password' => $alex['password']]);
        $second = $login->headers->getCookies()[0]->getValue();
        $session = $this->send('GET', '/me', [], $second)['sessionId'];
        $this->send('DELETE', "/sessions/$session", [], $a);
        $this->send('PATCH', '/me', ['displayName'=>'Alex', 'locale'=>'en', 'rewardsEnabled'=>true, 'safetyRevision'=>0], $a);
        $permissions = ['message', 'task'];
        $device = $this->enroll($alex, $permissions);
        $deviceId = $device['id'];
        $this->send('PATCH', "/devices/$deviceId", ['label'=>'Desk', 'permissions'=>$permissions], $a);
        $generation = $this->online($device);
        $this->send('POST', '/socket/ticket', ['protocol' => 2], $device['token']);

        $this->send('PATCH', '/availability', ['availability'=>'away', 'safetyRevision'=>$this->safetyVersion($a)], $device['token']);
        $template = ['label'=>'Break', 'permissions'=>$permissions];
        $preset = $this->send('POST', '/presets', $template, $a, 201)['id'];
        $this->send('GET', '/presets', [], $device['accountToken']);
        $this->send('PUT', "/presets/$preset", $template + ['revision'=>1], $a);
        $this->send('DELETE', "/presets/$preset", [], $a);
        $connection = $this->friends($sam, $alex);
        $target = ['delivery'=>'automatic', 'deviceId'=>$deviceId, 'permissions'=>$permissions, 'expiresIn'=>900];
        $shared = $this->send('POST', '/shared-groups', ['label'=>'Our club'], $a, 201)['id'];
        $social = $this->send('POST', '/invitations', ['kind'=>'group', 'groupId'=>$shared, 'label'=>'Join'], $a, 201);
        $secret = ['token'=>parse_url($social['url'], PHP_URL_FRAGMENT)];
        $this->send('POST', '/invitations/preview', $secret);
        $code = $this->send('POST', '/invitations/handoff', $secret, status: 201)['code'];
        $ticket = $this->send('POST', '/handoffs/redeem', ['code'=>$code])['ticket'];
        $other = $this->enroll($sam, []);
        $this->send('POST', '/handoffs/accept', ['ticket'=>$ticket], $other['accountToken']);
        $this->send('POST', '/invitations/accept', $secret, $s);
        $this->send('GET', '/invitations', [], $a);
        $roster = $this->send('GET', '/shared-groups', [], $a);
        $participant = $roster['groups'][0]['members'][1]['id'];
        $this->send('PATCH', "/shared-groups/$shared", ['memberId'=>$participant, 'action'=>'admin'], $a);
        $this->send('PUT', "/shared-groups/$shared/permission", $target + ['memberIds'=>[$participant],
            'safetyRevision'=>$roster['safetyRevision']], $a);
        $groupGrant = $this->send('GET', '/shared-groups', [], $s)['groups'][0]['grants'][0]['id'];
        $this->send('DELETE', "/group-permissions/$groupGrant", [], $a);
        $this->send('DELETE', '/invitations/'.$social['invitation']['id'], [], $s);
        $this->send('DELETE', "/shared-groups/$shared", [], $a);
        $grant = $this->send('PUT', "/connections/$connection/permission", $target + ['allowFlows'=>true, 'safetyRevision'=>$this->safetyVersion($a, '/connections')], $a)['id'];
        $group = ['label'=>'Reading club', 'connectionIds'=>[$connection]];
        $groupId = $this->send('POST', '/groups', $group, $s, 201)['id'];
        $this->send('PUT', "/groups/$groupId", ['label'=>'My club'] + $group, $s);
        $this->send('GET', '/connections', [], $s);
        $batch = $this->send('POST', "/groups/$groupId/requests", $this->message(['grantIds'=>[$grant]]), $s, 201);
        $this->command($batch['requests'][0]['id'], $device, $generation, 'reject');
        $this->send('DELETE', "/groups/$groupId", [], $s);

        $issued = $this->send('POST', '/links', $target + ['safetyRevision'=>$this->safetyVersion($a), 'label'=>'Hello', 'singleUse'=>false], $a, 201);
        $link = $issued['link']['id'];
        $exchange = ['token'=>parse_url($issued['url'], PHP_URL_FRAGMENT)];
        $first = $this->send('POST', '/guest/access', $exchange, status: 201);
        $launch = $this->send('POST', '/guest/handoff', [], $first['token'], 201)['code'];
        $guest = $this->send('POST', '/handoffs/redeem', ['code'=>$launch]);
        $this->send('GET', '/guest/session', [], $guest['token']);
        $this->send('GET', '/guest/session', [], $first['token']);
        $request = $this->send('POST', '/requests', $this->message(), $first['token'], 201);
        $this->send('POST', '/requests/'.$request['id'].'/cancel', [], $first['token']);
        $this->send('GET', '/activity/'.$request['id'], [], $a);
        $this->send('DELETE', '/guest/session', [], $first['token']);
        $this->send('POST', '/requests/'.$request['id'].'/report', ['category'=>'spam'], $a);
        $visit = $this->send('POST', '/guest/access', $exchange, status: 201);
        $this->send('GET', '/links', [], $a);
        $this->send('GET', "/links/$link/visits", [], $a);
        $this->send('DELETE', '/guest-sessions/'.$visit['sessionId'], [], $a);
        $this->send('PATCH', "/links/$link", ['enabled'=>false], $a);
        $this->send('DELETE', "/links/$link", [], $a);

        $graph = ['definition'=>Json::decode(file_get_contents(dirname(__DIR__, 2).'/contracts/examples/water-break.json'))];
        $this->send('POST', '/flows/validate', $graph, $s);
        $flow = $this->send('POST', '/flows', $graph + ['label'=>'Break'], $s, 201);
        $path = '/flows/'.$flow['id'];
        $this->send('GET', '/flows', [], $s);
        $this->send('GET', $path, [], $s);
        $updated = $this->send('PUT', $path, $graph + ['label'=>'Pause', 'revision'=>$flow['revision']], $s);
        $run = $this->send('POST', "$path/run", [
            'grantId'=>$grant, 'requestId'=>Secrets::id(), 'revision'=>$updated['revision'],
        ], $s, 201);
        $this->send('GET', '/flow-runs', [], $a);
        $this->send('GET', '/flow-runs/'.$run['id'], [], $s);
        $this->send('POST', '/flow-runs/'.$run['id'].'/stop', [], $a);
        $this->send('DELETE', $path, [], $s);

        $body = ['label'=>'Choose a movie', 'cost'=>4, 'achievement'=>false];
        $reward = $this->send('POST', '/rewards', $body, $a, 201);
        $path = '/rewards/'.$reward['id'];
        $price = $this->send('PUT', $path, ['cost'=>3, 'version'=>$reward['version']] + $body, $a);
        $this->send('POST', '/rewards/points', ['amount'=>5, 'requestId'=>Secrets::id(), 'label'=>'A walk'], $a, 201);
        $this->send('POST', "$path/claim", ['version'=>$price['version'], 'requestId'=>Secrets::id()], $a);
        $this->send('GET', '/rewards', [], $a);
        $this->send('GET', '/rewards/transactions', [], $a);
        $this->send('DELETE', $path, [], $a);

        $this->send('GET', '/activity', [], $s);
        $this->send('GET', '/activity/requests', [], $s);
        $this->send('GET', '/activity/security', [], $s);
        $this->send('POST', '/safety', ['action'=>'emergency_stop'], $a);
        $this->send('DELETE', "/permissions/$grant", [], $a);
        $this->send('DELETE', "/connections/$connection", [], $s);
        $block = $this->send('POST', '/blocks', ['handle'=>$sam['handle']], $a, 201);
        $this->send('DELETE', '/blocks/'.$block['id'], [], $a);
        $this->send('DELETE', "/devices/$deviceId", [], $a);
        $third = $this->member();
        $this->send('PATCH', '/me/password', ['password'=>$third['password'], 'newPassword'=>Secrets::token('p')], $third['token']);
        $this->send('POST', '/auth/logout', [], $s);
        $this->send('DELETE', '/me', ['password'=>$alex['password']], $a);
        $operations = array_column($this->operations(), 'operationId');
        self::assertCount(count($operations), array_unique($operations));
        self::assertEqualsCanonicalizing($operations, HttpContract::covered());
    }
}
