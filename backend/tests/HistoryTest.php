<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Support\{Json, Secrets};

final class HistoryTest extends ApiCase
{
    public function testHistoryRejectsNonMembersAndAmbiguousCursors(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        foreach (['/activity/requests', '/activity/security'] as $path) {
            $this->send('GET', $path, [], null, 401);
            $this->send('GET', $path, [], $device['token'], 403);
            foreach (['owner='.Secrets::id(), 'before[]=1', 'before=0.1', 'before=', 'before=1000000000000.1'] as $query) {
                $this->send('GET', "$path?$query", [], $owner['token'], 422);
            }
        }
        foreach (['filter=any', 'filter[]=guests', 'visit=123', 'visit[]=abc', 'filter=outgoing&visit='.Secrets::id(),
            'before=100.1', 'before=100.'.Secrets::id().'%0A'] as $query) {
            $this->send('GET', '/activity/requests?'.$query, [], $owner['token'], 422);
        }
        foreach (['filter=all', 'visit='.Secrets::id(), 'before=100.0', 'before=100.01', 'before=100.100000'] as $query) {
            $this->send('GET', '/activity/security?'.$query, [], $owner['token'], 422);
        }
    }

    public function testPagingAcrossBothDirectionsUsesTheCreationTimeAndIdOfTheLastVisibleRow(): void
    {
        $a = $this->member();
        $b = $this->member();
        $other = $this->member();
        $first = $this->enroll($a);
        $second = $this->enroll($b);
        $insert = function (array $to, array $from, array $device, int $at): string {
            $id = Secrets::id();
            $this->s->db->execute("INSERT INTO interactions (id, owner_id, sender_id, device_id, generation, grant_id,
                request_key, kind, randomized, duration, status, deadline, authorized_until, created_at, updated_at)
                VALUES (?, ?, ?, ?, ?, ?, ?, 'message', 0, 5, 'completed', ?, ?, ?, ?)",
                [$id, $to['id'], $from['id'], $device['id'], Secrets::id(), Secrets::id(),
                    Secrets::digest(Secrets::id()), $at + 15, $at + 60, $at, $at + 5]);
            return $id;
        };
        $at = time() - 60;
        $expected = [];
        for ($i = 0; $i < 109; ++$i) {
            $time = $at - intdiv($i, 63);
            $id = $i % 2 ? $insert($a, $b, $first, $time) : $insert($b, $a, $second, $time);
            $expected[] = ['id' => $id, 'createdAt' => $time, 'direction' => $i % 2 ? 'incoming' : 'outgoing'];
        }
        $insert($b, $other, $second, $at);
        usort($expected, static fn ($x, $y) => $y['createdAt'] <=> $x['createdAt'] ?: strcmp($y['id'], $x['id']));
        $path = '/activity/requests';
        $page = $this->send('GET', $path, [], $a['token']);
        self::assertSame($expected[24]['createdAt'].'.'.$expected[24]['id'], $page['next']);
        $new = $insert($a, $b, $first, $at + 10);
        $this->s->db->execute('UPDATE interactions SET updated_at = ? WHERE id = ?', [time(), $expected[56]['id']]);
        $seen = [];
        for ($i = 0; $i < 5; ++$i) {
            if ($i) $page = $this->send('GET', $path.'?before='.$page['next'], [], $a['token']);
            foreach ($page['entries'] as $row) {
                self::assertSame($b['handle'], $row['peer']);
                $seen[] = array_intersect_key($row, $expected[0]);
            }
        }
        self::assertSame($expected, $seen);
        self::assertNull($page['next']);
        self::assertSame($new, $this->send('GET', $path, [], $a['token'])['entries'][0]['id']);
        foreach (['incoming', 'outgoing'] as $direction) {
            $entries = $this->send('GET', "$path?filter=$direction", [], $a['token'])['entries'];
            self::assertCount(25, $entries);
            self::assertSame([$direction], array_unique(array_column($entries, 'direction')));
        }
        self::assertSame([], $this->send('GET', "$path?filter=guests", [], $a['token'])['entries']);
    }

    public function testSecurityTiesAreScopedToOneAccountEvenAsNewRecordsArrive(): void
    {
        $a = $this->member();
        $b = $this->member();
        $insert = function (string $owner, int $time): string {
            $id = Secrets::id();
            $this->s->db->execute("INSERT INTO audit (owner_id, event, subject_id, context, occurred_at)
                VALUES (?, 'session_revoked', ?, JSON_OBJECT(), ?)", [$owner, $id, $time]);
            return $id;
        };
        $at = time() + 10;
        $ids = [];
        foreach ([$at => 64, $at - 1 => 42] as $second => $amount) {
            for ($n = 0; $n < $amount; ++$n) {
                $insert($b['id'], $second);
                $ids[] = $insert($a['id'], $second);
            }
        }
        $path = '/activity/security';
        $page = $this->send('GET', $path, [], $a['token']);
        self::assertSame($at.'.25', $page['next']);
        array_splice($ids, 64, 0, [$insert($a['id'], $at)]);
        $latest = $insert($a['id'], $at + 1);
        $seen = [];
        for ($i = 0; $i < 5; ++$i) {
            if ($i) $page = $this->send('GET', $path.'?before='.$page['next'], [], $a['token']);
            foreach ($page['entries'] as $row) {
                self::assertArrayNotHasKey('id', $row);
                if ($row['event'] === 'session_revoked') $seen[] = $row['subjectId'];
            }
        }
        self::assertNull($page['next']);
        self::assertSame($ids, $seen);
        self::assertSame($latest, $this->send('GET', $path, [], $a['token'])['entries'][0]['subjectId']);
    }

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
        $this->command($id, $device, $generation, 'claim');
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
            'delivery' => 'automatic', 'safetyRevision' => $this->safetyVersion($owner['token']),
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
        $scoped = '/activity/requests?filter=guests&visit='.$first['sessionId'];
        foreach ([$first, $second] as $visit) {
            foreach ([$path, $scoped, '/activity/security'] as $url) $this->send('GET', $url, [], $visit['token'], 403);
        }
        self::assertSame([$id], array_column($this->send('GET', $scoped, [], $owner['token'])['entries'], 'id'));
        self::assertSame(['entries' => [], 'next' => null], $this->send('GET', $scoped, [], $other['token']));
        self::assertCount(2, $this->send('GET', '/activity/requests?filter=guests', [], $owner['token'])['entries']);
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
        self::assertSame([$ended['interaction']], $this->send('GET', $scoped, [], $owner['token'])['entries']);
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
