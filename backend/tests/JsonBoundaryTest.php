<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Security\Auth;
use YoursRemotely\Support\{Fault, Json};
use Symfony\Component\HttpFoundation\Request;

final class JsonBoundaryTest extends ApiCase
{
    public function testDuplicateSafetyFieldsCannotChangeAccountState(): void
    {
        $member = $this->member();
        $request = Request::create('/api/v1/safety', 'POST', cookies: [Auth::COOKIE => $member['token']],
            server: ['REMOTE_ADDR' => $this->ip, 'CONTENT_TYPE' => 'application/json',
                'HTTP_X_YOURS_REMOTELY_CLIENT' => '1', 'HTTP_ORIGIN' => $this->s->config->origin],
            content: '{"action":"resume","act\u0069on":"pause"}');
        $response = $this->api->handle($request);
        self::assertSame(400, $response->getStatusCode());
        self::assertSame(['error' => 'invalid_json', 'field' => null], Json::decode($response->getContent()));
        $profile = $this->send('GET', '/me', [], $member['token']);
        self::assertFalse($profile['paused']);
        self::assertSame(0, $profile['safetyRevision']);
    }

    public function testRepeatedNamesAreRejectedAtEveryLevel(): void
    {
        foreach ([
            '{"v":2,"v":1}',
            '{"v":2,"\u0076":1}',
            '{"first":[{"labels":{"x":1,"x":1}}]}',
            '{"x":{"y":{"z":0}},"x":{}}',
            '{"a:b":1,"a\u003ab":2}',
            '{"":"first","":"second"}',
            '{"0":true}',
            '{"x":{"1":"not a list"}}',
            '{"unterminated":"',
        ] as $text) {
            try {
                Json::object($text);
                self::fail('Ambiguous or malformed input accepted');
            } catch (Fault $error) {
                self::assertSame('invalid_json', $error->error);
                self::assertSame(400, $error->status);
            }
        }
    }

    public function testSeparateObjectsAndQuotedDelimitersStayValid(): void
    {
        $item = ['id' => 1, 'a:b' => "a:b \"quoted\": \\\":: 🚀", 'list' => [1, false, ':']];
        $text = Json::encode(['steps' => [$item, $item], 'empty' => (object) [], 'value' => 'a:::b']);
        $valid = Json::object($text);
        self::assertSame([$item, $item], $valid['steps']);
        self::assertInstanceOf(\stdClass::class, $valid['empty']);
        self::assertSame('a:::b', $valid['value']);
        self::assertSame([':' => ':'], Json::object('{"\u003a":"\u003a"}'));
        self::assertSame([], Json::object('{}'));
    }
}
