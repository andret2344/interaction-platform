<?php
declare(strict_types=1);

namespace Interaction\Tests;

use Interaction\Http\Api;
use Interaction\Security\Auth;
use Interaction\Services;
use Interaction\Support\{Config, Json, Secrets};
use PHPUnit\Framework\TestCase;
use Symfony\Component\HttpFoundation\{Request, Response};

abstract class ApiCase extends TestCase
{
    protected Services $s;
    protected Api $api;
    protected string $ip;
    private array $owners = [];

    protected function setUp(): void
    {
        if (getenv('APP_ENV') !== 'test') {
            self::fail('Use the isolated test configuration with APP_ENV=test');
        }
        $this->s = new Services(Config::load());
        $this->api = new Api($this->s);
        $this->ip = '2001:db8::'.bin2hex(random_bytes(2)).':'.bin2hex(random_bytes(2));
    }

    protected function tearDown(): void
    {
        foreach ($this->owners as $owner) {
            $this->s->db->execute('DELETE FROM users WHERE id = ?', [$owner]);
        }
    }

    protected function call(string $method, string $path, array $data = [], ?string $token = null, array $headers = []): Response
    {
        $server = $headers + [
            'REMOTE_ADDR' => $this->ip, 'CONTENT_TYPE' => 'application/json',
            'HTTP_X_INTERACTION_CLIENT' => '1', 'HTTP_ORIGIN' => $this->s->config->origin,
        ];
        $cookies = [];
        if ($token && str_starts_with($token, 'w_')) {
            $cookies[Auth::COOKIE] = $token;
        } elseif ($token) {
            $server['HTTP_AUTHORIZATION'] = 'Bearer '.$token;
        }
        $request = Request::create('/api/v1'.$path, $method, cookies: $cookies, server: $server, content: Json::encode((object) $data));
        $response = $this->api->handle($request);
        HttpContract::check($request, $response);
        self::assertStringContainsString('no-store', $response->headers->get('Cache-Control'));
        return $response;
    }

    protected function send(string $method, string $path, array $data = [], ?string $token = null, int $status = 200): array
    {
        $response = $this->call($method, $path, $data, $token);
        $json = Json::decode($response->getContent());
        self::assertSame($status, $response->getStatusCode(), "$method $path ".($json['error'] ?? ''));
        return $json;
    }

    protected function member(): array
    {
        $creds = ['handle' => 'sample_'.bin2hex(random_bytes(6)), 'password' => Secrets::token('p')];
        $response = $this->call('POST', '/auth/register', $creds + ['displayName' => 'Test account']);
        self::assertSame(201, $response->getStatusCode());
        $cookie = $response->headers->getCookies()[0];
        self::assertTrue($cookie->isHttpOnly());
        self::assertSame('strict', $cookie->getSameSite());
        $token = $cookie->getValue();
        self::assertStringNotContainsString($token, $response->getContent());
        $user = $this->send('GET', '/me', [], $token);
        $this->owners[] = $user['id'];
        return $creds + ['token' => $token, 'id' => $user['id'], 'session' => $user['sessionId']];
    }

    protected function friends(array $a, array $b): string
    {
        $id = $this->send('POST', '/connections', ['handle' => $b['handle']], $a['token'], 201)['id'];
        $this->send('PATCH', "/connections/$id", ['accept' => true], $b['token']);
        return $id;
    }

    protected function safetyVersion(string $token, string $resource = '/me'): int
    {
        return $this->send('GET', $resource, [], $token)['safetyRevision'];
    }

    protected function grant(string $connection, array $owner, array $device, array $permissions = ['message']): string
    {
        return $this->send('PUT', "/connections/$connection/permission", [
            'deviceId' => $device['id'], 'permissions' => $permissions, 'expiresIn' => 3600,
            'safetyRevision' => $this->safetyVersion($owner['token'], '/connections'),
        ], $owner['token'])['id'];
    }

    protected function online(array $device): string
    {
        $actor = $this->s->auth->identify($device['token']);
        $generation = $this->s->state->connect($actor);
        $this->s->state->acknowledge($actor, $generation);
        return $generation;
    }

    protected function command(string $id, array $device, string $generation, string $action, ?array $result = null, int $status = 200): array
    {
        $payload = compact('generation', 'action');
        if ($result !== null) {
            $payload['result'] = (object) $result;
        }
        return $this->send('POST', "/requests/$id/decision", $payload, $device['token'], $status);
    }

    protected function message(array $overrides = []): array
    {
        return $overrides + ['requestId' => Secrets::id(), 'kind' => 'message', 'duration' => 15, 'config' => ['text' => 'Hi!']];
    }

    protected function enroll(array $owner, array $permissions = ['message']): array
    {
        return $this->send('POST', '/devices/enroll', [
            'handle' => $owner['handle'], 'password' => $owner['password'],
            'label' => 'Test desktop', 'permissions' => $permissions,
        ], status: 201);
    }
}
