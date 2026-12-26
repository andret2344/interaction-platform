<?php
declare(strict_types=1);

namespace Interaction\Tests;

use Interaction\Support\{Json, Secrets};

final class HistoryTest extends ApiCase
{
    public function testOnlyParticipantsCanReadTheOrderedRequestTimeline(): void
    {
        $owner = $this->member();
        $friend = $this->member();
        $stranger = $this->member();
        $device = $this->enroll($owner);
        $grant = $this->grant($this->friends($owner, $friend), $owner, $device);
        $generation = $this->online($device);
        $text = Secrets::id();
        $request = $this->send('POST', '/requests', $this->message([
            'grantId' => $grant, 'config' => ['text' => $text],
        ]), $friend['token'], 201);
        $id = $request['id'];
        $path = "/activity/$id";
        $this->send('GET', $path, [], null, 401);
        $this->send('GET', $path, [], $device['token'], 403);
        $foreign = $this->send('GET', $path, [], $stranger['token'], 404);
        self::assertSame($foreign, $this->send('GET', '/activity/'.Secrets::id(), [], $stranger['token'], 404));
        $incoming = $this->send('GET', $path, [], $owner['token']);
        self::assertSame('incoming', $incoming['interaction']['direction']);
        self::assertSame($friend['handle'], $incoming['interaction']['peer']);
        self::assertSame('Test desktop', $incoming['deviceLabel']);
        self::assertNull($incoming['visitExpiresAt']);
        self::assertSame(15, $incoming['duration']);
        self::assertSame(['requested'], array_column($incoming['timeline'], 'status'));
        $this->command($id, $device, $generation, 'accept');
        $this->command($id, $device, $generation, 'start');
        $active = $this->send('GET', $path, [], $friend['token']);
        self::assertSame('outgoing', $active['interaction']['direction']);
        self::assertSame($owner['handle'], $active['interaction']['peer']);
        self::assertNull($active['deviceLabel']);
        self::assertNull($active['visitExpiresAt']);
        self::assertSame(['requested', 'accepted', 'executing'], array_column($active['timeline'], 'status'));
        foreach ([$incoming, $active] as $entry) {
            self::assertFalse(str_contains(Json::encode($entry), $text));
            foreach (['config', 'deviceId', 'generation', 'grantId', 'requestId'] as $name) {
                self::assertArrayNotHasKey($name, $entry['interaction']);
            }
        }
        $this->command($id, $device, $generation, 'complete', []);
        $done = $this->send('GET', $path, [], $owner['token']);
        self::assertSame(['requested', 'accepted', 'executing', 'completed'], array_column($done['timeline'], 'status'));
        self::assertSame('completed', $done['interaction']['status']);
        self::assertSame($done['interaction'], $this->send('GET', '/activity', [], $owner['token'])['interactions'][0]);
        $this->send('DELETE', '/me', ['password' => $friend['password']], $friend['token']);
        $this->send('GET', $path, [], $owner['token'], 404);
    }

    public function testTheOwnerCanIdentifyAndEndOnlyTheVisitBehindARequest(): void
    {
        $owner = $this->member();
        $other = $this->member();
        $device = $this->enroll($owner);
        $this->online($device);
        $created = $this->send('POST', '/links', [
            'deviceId' => $device['id'], 'permissions' => ['message'], 'label' => 'Workshop',
            'singleUse' => false, 'maxConcurrent' => 2, 'expiresIn' => 600,
        ], $owner['token'], 201);
        $join = fn () => $this->send('POST', '/guest/access', [
            'token' => parse_url($created['url'], PHP_URL_FRAGMENT),
        ], status: 201);
        $first = $join();
        $second = $join();
        $id = $this->send('POST', '/requests', $this->message(), $first['token'], 201)['id'];
        $otherId = $this->send('POST', '/requests', $this->message(), $second['token'], 201)['id'];
        $path = "/activity/$id";
        foreach ([$first, $second] as $visit) $this->send('GET', $path, [], $visit['token'], 403);
        $this->send('GET', $path, [], $other['token'], 404);
        $detail = $this->send('GET', $path, [], $owner['token']);
        self::assertSame('Workshop', $detail['interaction']['peer']);
        self::assertSame($first['sessionId'], $detail['interaction']['guestId']);
        self::assertSame($first['expiresAt'], $detail['visitExpiresAt']);
        self::assertSame($created['link']['id'], $detail['interaction']['linkId']);
        self::assertFalse(str_contains(Json::encode($detail), $second['sessionId']));
        $this->send('DELETE', '/guest-sessions/'.$detail['interaction']['guestId'], [], $owner['token']);
        $this->send('GET', '/guest/session', [], $first['token'], 410);
        $ended = $this->send('GET', $path, [], $owner['token']);
        self::assertSame(['requested', 'cancelled'], array_column($ended['timeline'], 'status'));
        self::assertSame('guest_removed', $ended['interaction']['reason']);
        self::assertNull($ended['visitExpiresAt']);
        $active = $this->send('GET', "/activity/$otherId", [], $owner['token']);
        self::assertSame($second['sessionId'], $active['interaction']['guestId']);
        self::assertSame('requested', $active['interaction']['status']);
        self::assertSame($second['expiresAt'], $active['visitExpiresAt']);
        self::assertSame([$otherId], array_column($this->send('GET', '/guest/session', [], $second['token'])['requests'], 'id'));
    }
}
