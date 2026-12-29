<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Http\Api;
use YoursRemotely\Security\Auth;
use YoursRemotely\Services;
use YoursRemotely\Support\{Config, Json, Secrets};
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
        $this->ip = self::address();
    }

    /** A documentation address in its own /64, which is what the service counts as one source. */
    protected static function address(): string
    {
        return '2001:db8:'.bin2hex(random_bytes(2)).':'.bin2hex(random_bytes(2)).'::1';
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
            'HTTP_X_YOURS_REMOTELY_CLIENT' => '1', 'HTTP_ORIGIN' => $this->s->config->origin,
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

    protected function mailCode(string $email, string $purpose): string
    {
        $code = null;
        $sent = $this->s->codes->dispatch(static function ($address, $kind, $value, $locale) use ($email, $purpose, &$code) {
            if ($email === $address && $kind === $purpose && in_array($locale, ['en', 'pl'], true)) $code = $value;
            return true;
        });
        self::assertTrue($sent && is_string($code) && strlen($code) === ($purpose === 'reset' ? 20 : 16),
            'Expected exactly one local delivery');
        return $code;
    }

    protected function desktopMember(?string $email = null): array
    {
        $creds = ['handle' => 'desk_'.bin2hex(random_bytes(6)), 'password' => Secrets::token('p')];
        $register = $creds + ['locale' => 'pl', 'label' => 'Laptop'];
        if ($email !== null) $register['email'] = $email;
        $response = $this->call('POST', '/devices/register', $register);
        self::assertSame(201, $response->getStatusCode());
        self::assertSame([], $response->headers->getCookies());
        $device = Json::decode($response->getContent());
        self::assertSame([], $device['permissions']);
        self::assertStringStartsWith('d_', $device['token']);
        $this->send('GET', '/me', [], $device['token'], 403);
        $login = $this->call('POST', '/auth/login', $creds);
        self::assertSame(200, $login->getStatusCode());
        $token = $login->headers->getCookies()[0]->getValue();
        $user = $this->send('GET', '/me', [], $token);
        $this->owners[] = $user['id'];
        self::assertSame('pl', $user['locale']);
        self::assertSame($creds['handle'], $user['displayName']);
        self::assertSame([$device['id']], array_column($user['devices'], 'id'));
        self::assertCount(1, $user['sessions']);
        return $creds + ['token' => $token, 'id' => $user['id'], 'device' => $device];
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
            'delivery' => 'automatic',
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
        $device = $this->send('POST', '/devices/enroll', [
            'handle' => $owner['handle'], 'password' => $owner['password'],
            'label' => 'Test desktop',
        ], status: 201);
        self::assertSame([], $device['permissions']);
        if ($permissions) {
            $this->send('PATCH', '/devices/'.$device['id'], [
                'previousPermissions' => [], 'permissions' => $permissions,
            ], $device['token']);
            $device['permissions'] = $permissions;
        }
        return $device;
    }
}
