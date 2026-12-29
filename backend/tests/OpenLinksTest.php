<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Http\Api;
use YoursRemotely\Services;
use YoursRemotely\Support\{Config, Json, Secrets};

final class OpenLinksTest extends ApiCase
{
    private function link(array $owner, array $device, array $overrides = []): array
    {
        $data = $overrides + [
            'delivery' => 'automatic', 'safetyRevision' => $this->safetyVersion($owner['token']),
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

    public function testNewEffectsRequireExplicitAccessAndHaveIndependentDeviceLimits(): void
    {
        $owner = $this->member();
        $effects = ['open_tab','image_overlay','keyboard_mess'];
        $device = $this->enroll($owner, ['message', ...$effects]);
        $generation = $this->online($device);
        [, $limited] = $this->link($owner, $device);
        [$id, $token] = $this->link($owner, $device, ['permissions'=>$effects, 'maxConcurrent'=>3, 'maxRequests'=>15]);
        [, $other] = $this->link($owner, $device, ['permissions'=>$effects]);
        $note = $this->join($limited);
        $guest = $this->join($token);
        $another = $this->join($other);
        $modules = Json::decode(file_get_contents(__DIR__.'/../../contracts/catalog.v1.json'))['interactions'];
        foreach ($effects as $kind) {
            $config = $modules[$kind]['examples']['en'];
            $duration = $modules[$kind]['duration']['default'];
            $submit = fn () => ['requestId'=>Secrets::id(), 'kind'=>$kind, 'config'=>$config, 'duration'=>$duration];
            $this->send('POST', '/requests', $submit(), $note, 403);
            $entry = $this->send('POST', '/requests', $submit(), $guest, 201);
            $this->command($entry['id'], $device, $generation, 'claim');
            $this->command($entry['id'], $device, $generation, 'start');
            if ($kind === 'open_tab') $this->command($entry['id'], $device, $generation, 'complete', []);
            $this->send('POST', '/requests', $submit(), $another, $kind === 'open_tab' ? 429 : 409);
            $history = Json::encode($this->send('GET', '/activity', [], $owner['token']));
            self::assertStringNotContainsString(reset($config), $history);
        }
        $this->send('DELETE', '/links/'.$id, [], $owner['token']);
        self::assertSame(2, $this->s->db->value("SELECT COUNT(*) FROM interactions WHERE device_id = ? AND status = 'cancelled' AND config IS NULL", [$device['id']]));
    }

    public function testReplacingAnExpiredComputerNeedsFreshConsentAndCannotExpandAccessOrTransferAVisit(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $limited = $this->enroll($owner, []);
        $next = $this->enroll($owner, ['message', 'reaction']);
        $other = $this->enroll($this->member());
        $pin = (string)random_int(100000, 999999);
        [$id, $token] = $this->link($owner, $device, ['expiresIn'=>null, 'pin'=>$pin, 'maxUses'=>2]);
        $this->online($device);
        $guest = $this->join($token, compact('pin'));
        $first = $this->send('POST', '/requests', $this->message(), $guest, 201);
        $path = "/links/$id";
        $move = ['previousDeviceId'=>$device['id'], 'deviceId'=>$next['id'], 'delivery'=>'automatic',
            'permissions'=>['message'], 'safetyRevision'=>$this->safetyVersion($owner['token'])];
        $this->send('PATCH', $path, $move, $owner['token'], 409);
        $this->s->db->execute('UPDATE devices SET expires_at = ? WHERE id = ?', [time()-1, $device['id']]);
        $offline = $this->send('GET', '/guest/session', [], $guest);
        self::assertFalse($offline['online']);
        self::assertGreaterThan(time(), $offline['expiresAt']);
        $this->send('POST', '/requests', $this->message(), $guest, 409);
        $this->send('PATCH', $path, $move, $guest, 403);
        $this->send('PATCH', $path, $move, $next['token'], 403);
        $this->send('PATCH', $path, $move, $other['accountToken'], 404);
        $this->send('PATCH', $path, $move, $limited['accountToken'], 403);
        $this->send('PATCH', $path, ['deviceId'=>$limited['id']] + $move, $owner['token'], 403);
        $this->send('PATCH', $path, ['deviceId'=>$other['id']] + $move, $owner['token'], 404);
        $this->send('PATCH', $path, ['permissions'=>['message','reaction']] + $move, $owner['token'], 409);
        $this->send('PATCH', $path, ['safetyRevision'=>0] + $move, $owner['token'], 409);
        foreach (array_keys($move) as $key) {
            $this->send('PATCH', $path, array_diff_key($move, [$key=>true]), $owner['token'], 422);
        }
        $this->send('PATCH', $path, $move + ['enabled'=>true], $owner['token'], 422);
        $result = $this->send('PATCH', $path, $move, $next['accountToken']);
        self::assertSame($next['id'], $result['deviceId']);
        self::assertSame(['message'], $result['permissions']);
        self::assertSame([1, 2, null, 0, true], [$result['uses'], $result['maxUses'], $result['expiresAt'],
            $result['activeGuests'], $result['pinProtected']]);
        self::assertSame('cancelled', $this->s->db->value('SELECT status FROM interactions WHERE id = ?', [$first['id']]));
        $this->send('GET', '/guest/session', [], $guest, 410);
        $this->send('POST', '/guest/access', compact('token'), status: 401);
        $visitor = $this->join($token, compact('pin'));
        $this->online($next);
        $last = $this->send('POST', '/requests', $this->message(), $visitor, 201);
        self::assertSame($next['id'], $this->s->db->value('SELECT device_id FROM interactions WHERE id = ?', [$last['id']]));
        $this->send('PATCH', $path, $move, $owner['token'], 410);
        $this->send('POST', '/guest/access', compact('token','pin'), status: 410);
    }

    public function testMovingADisabledLinkCannotEnableOrExtendIt(): void
    {
        $owner = $this->member();
        $expired = $this->enroll($owner);
        $target = $this->enroll($owner);
        [$id, $token] = $this->link($owner, $expired);
        $path = "/links/$id";
        $disabled = $this->send('PATCH', $path, ['enabled'=>false], $owner['token']);
        $this->s->db->execute('UPDATE devices SET expires_at = ? WHERE id = ?', [time()-1, $expired['id']]);
        $move = ['deviceId'=>$target['id'], 'previousDeviceId'=>$expired['id'], 'permissions'=>['message'],
            'delivery'=>'automatic', 'safetyRevision'=>$this->safetyVersion($owner['token'])];
        $moved = $this->send('PATCH', $path, $move, $owner['token']);
        self::assertSame('disabled', $moved['state']);
        self::assertSame($disabled['expiresAt'], $moved['expiresAt']);
        $this->send('POST', '/guest/access', compact('token'), status: 403);
        $this->send('DELETE', $path, [], $owner['token']);
        $this->send('PATCH', $path, $move, $owner['token'], 410);
    }

    public function testHistoryCannotSelectAnotherOwnerOrUseAnUnscopedCursor(): void
    {
        $owner = $this->member();
        $other = $this->member();
        $device = $this->enroll($owner);
        [$id, $url] = $this->link($owner, $device);
        $guest = $this->join($url);
        $cursor = time().'.'.Secrets::id();
        $path = "/links/$id/visits";
        $this->send('GET', "$path?view=all&before=$cursor", [], $other['token'], 404);
        foreach (['/links', $path] as $base) {
            $this->send('GET', "$base?view=all", [], null, 401);
            foreach ([$guest, $device['token']] as $token) {
                $this->send('GET', "$base?view=current", [], $token, 403);
                $this->send('GET', "$base?view=all&before=$cursor", [], $token, 403);
            }
            foreach (['view=any', 'view[]=all', 'view=all&owner='.$other['id'], 'before='.$cursor,
                'view=current&before='.$cursor, 'view=all&before[]=1', 'view=all&before=0.1',
                'view=all&before='.$cursor.'%0A', 'view=all&before=1000000000000.'.Secrets::id()] as $query) {
                $this->send('GET', "$base?$query", [], $owner['token'], 422);
            }
        }
    }

    public function testRetainedLinkPagesPreserveCurrentManagementAndDoNotIncludeSecrets(): void
    {
        $owner = $this->member();
        $other = $this->member();
        $device = $this->enroll($owner);
        $this->link($other, $this->enroll($other));
        [$active, $url] = $this->link($owner, $device, ['pin' => '5812']);
        [$disabled] = $this->link($owner, $device);
        $this->send('PATCH', "/links/$disabled", ['enabled' => false], $owner['token']);
        [$used, $once] = $this->link($owner, $device, ['singleUse' => true]);
        $visitor = $this->join($once);
        $this->online($device);
        $this->send('POST', '/requests', $this->message(), $visitor, 201);
        $token = $owner['token'];
        $current = $this->send('GET', '/links?view=current', [], $token);
        self::assertEqualsCanonicalizing([$active, $disabled, $used], array_column($current['links'], 'id'));
        self::assertTrue(array_column($current['links'], 'pinProtected', 'id')[$active]);
        $this->send('DELETE', '/guest/session', [], $visitor);
        $expected = [$active, $disabled, $used];
        $time = time() - 300;
        $this->s->db->execute('UPDATE open_links SET created_at = ? WHERE owner_id = ?', [$time, $owner['id']]);
        for ($i = 0; $i < 205; ++$i) {
            $expected[] = $id = Secrets::id();
            $this->s->db->execute("INSERT INTO open_links (id, owner_id, device_id, label, digest, permissions,
                single_use, max_requests, max_concurrent, max_guests, created_at, expires_at)
                VALUES (?, ?, ?, 'Archived', ?, JSON_ARRAY('message'), 0, 1, 1, 1, ?, ?)",
                [$id, $owner['id'], $device['id'], Secrets::digest(Secrets::id()), $time, $time + 60]);
        }
        rsort($expected, SORT_STRING);
        $current = $this->send('GET', '/links?view=current', [], $token);
        self::assertEqualsCanonicalizing([$active, $disabled], array_column($current['links'], 'id'));
        $summary = $this->send('GET', '/links', [], $token);
        self::assertCount(200, $summary['links']);
        self::assertArrayNotHasKey('next', $summary);
        $query = '/links?view=all';
        foreach (array_chunk($expected, 25) as $ids) {
            $page = $this->send('GET', $query, [], $token);
            self::assertSame($ids, array_column($page['links'], 'id'));
            self::assertSame($current['safetyRevision'], $page['safetyRevision']);
            foreach ([$url, 'pin_hash', 'digest'] as $secret) {
                self::assertFalse(str_contains(Json::encode($page), $secret));
            }
            $query = '/links?view=all&before='.$page['next'];
        }
        self::assertNull($page['next']);
    }

    public function testOlderEndedVisitsKeepLiveSessionsAndTheirCountsOnEveryPage(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $this->online($device);
        [$id, $url] = $this->link($owner, $device);
        [, $unrelated] = $this->link($owner, $device);
        $this->join($unrelated);
        $guest = $this->join($url);
        $this->send('POST', '/requests', $this->message(), $guest, 201);
        $live = $this->send('GET', '/guest/session', [], $guest)['sessionId'];
        $this->s->db->execute('UPDATE guests SET created_at = ? WHERE id = ?', [time() - 900, $live]);
        $expected = [];
        for ($i = 0; $i < 125; ++$i) {
            $visit = Secrets::id();
            $time = time() - 300 - intdiv($i, 61);
            $expected[] = $time.'.'.$visit;
            $this->s->db->execute('INSERT INTO guests (id, link_id, digest, created_at, expires_at, revoked_at)
                VALUES (?, ?, ?, ?, ?, ?)', [$visit, $id, Secrets::digest(Secrets::id()), $time,
                    $time + ($i % 2 ? 600 : 60), $i % 2 ? $time + 90 : null]);
        }
        rsort($expected, SORT_STRING);
        $path = "/links/$id/visits";
        $token = $owner['token'];
        $summary = $this->send('GET', $path, [], $token);
        self::assertCount(100, $summary['visits']);
        self::assertArrayNotHasKey('next', $summary);
        $pinned = $this->send('GET', "$path?view=current", [], $token)['visits'];
        self::assertSame([$live], array_column($pinned, 'id'));
        self::assertSame(1, $pinned[0]['requestCount']);
        $query = "$path?view=all";
        foreach (array_chunk($expected, 25) as $index => $ids) {
            $page = $this->send('GET', $query, [], $token);
            self::assertCount(26, $page['visits']);
            self::assertSame($pinned[0], $page['visits'][0]);
            self::assertSame($ids, array_map(static fn ($row) => $row['createdAt'].'.'.$row['id'], array_slice($page['visits'], 1)));
            self::assertSame($index < 4 ? $ids[24] : null, $page['next']);
            $query = "$path?view=all&before=".$page['next'];
        }
        $this->send('DELETE', '/guest-sessions/'.$live, [], $token);
        self::assertSame([], $this->send('GET', "$path?view=current", [], $token)['visits']);
        $last = $this->send('GET', "$path?view=all&before=".$expected[124], [], $token);
        self::assertSame([$live], array_column($last['visits'], 'id'));
        self::assertNotNull($last['visits'][0]['revokedAt']);
    }

    public function testRemovingOneLinkPermissionStopsOnlyDependentRequests(): void
    {
        $owner = $this->member();
        $scope = ['message', 'reaction'];
        $device = $this->enroll($owner, $scope);
        $generation = $this->online($device);
        [$id, $url] = $this->link($owner, $device, ['permissions' => $scope, 'maxConcurrent' => 3]);
        [, $otherUrl] = $this->link($owner, $device, ['permissions' => $scope]);
        $a = $this->join($url);
        $b = $this->join($url);
        $other = $this->join($otherUrl);
        $reaction = fn () => $this->message(['kind' => 'reaction', 'config' => ['symbol' => 'heart'], 'duration' => 5]);
        $running = $this->send('POST', '/requests', $reaction(), $a, 201)['id'];
        $this->command($running, $device, $generation, 'claim');
        $this->command($running, $device, $generation, 'start');
        $pending = $this->send('POST', '/requests', $reaction(), $b, 201)['id'];
        $kept = $this->send('POST', '/requests', $this->message(), $b, 201)['id'];
        $revision = $this->safetyVersion($owner['token']);
        $remove = ['removePermissions' => ['reaction']];
        $link = $this->send('PATCH', "/links/$id", $remove, $owner['token']);
        self::assertSame(['message'], $link['permissions']);
        self::assertSame(2, $link['activeGuests']);
        self::assertSame('active', $link['state']);
        self::assertSame($revision + 1, $this->safetyVersion($owner['token']));
        $this->send('PATCH', "/links/$id", $remove, $owner['token']);
        self::assertSame($revision + 1, $this->safetyVersion($owner['token']));
        self::assertSame(1, $this->s->db->value("SELECT COUNT(*) FROM audit WHERE subject_id = ? AND event = 'link_narrowed'", [$id]));
        foreach ([$a, $b, $this->join($url)] as $guest) {
            self::assertSame(['message'], $this->send('GET', '/guest/session', [], $guest)['permissions']);
            $this->send('POST', '/requests', $reaction(), $guest, 403);
        }
        self::assertSame($scope, $this->send('GET', '/guest/session', [], $other)['permissions']);
        $snapshot = $this->s->state->snapshot($this->s->auth->identify($device['token']), $generation);
        self::assertSame([$kept], array_column($snapshot['requests'], 'id'));
        self::assertSame(['message'], array_column($snapshot['grants'], 'permissions', 'id')[$id]);
        self::assertSame(2, $this->s->db->value(
            "SELECT COUNT(*) FROM interactions WHERE id IN (?, ?) AND status = 'cancelled'
                AND config IS NULL AND reason = 'link_narrowed'", [$running, $pending]
        ));
        $this->command($running, $device, $generation, 'complete', [], 409);
        $this->command($pending, $device, $generation, 'claim', status: 409);
        $this->command($kept, $device, $generation, 'claim');
        $this->command($kept, $device, $generation, 'start');
        $this->command($kept, $device, $generation, 'complete', []);
        $this->send('POST', '/requests', $reaction(), $other, 201);
    }

    public function testPermissionCutsCannotAddAccessOrResumeAnOlderLink(): void
    {
        $owner = $this->member();
        $foreign = $this->member();
        $permissions = ['message', 'reaction', 'sound'];
        $device = $this->enroll($owner, $permissions);
        [$id, $url] = $this->link($owner, $device, compact('permissions'));
        $path = "/links/$id";
        $guest = $this->join($url);
        $remove = ['removePermissions' => ['sound']];
        $this->send('PATCH', $path, $remove, $foreign['token'], 404);
        foreach ([$guest, $device['token']] as $token) $this->send('PATCH', $path, $remove, $token, 403);
        foreach ([[], null, 'sound', [false], ['sound', 'sound'], ['unknown'], [' sound ']] as $invalid) {
            $this->send('PATCH', $path, ['removePermissions' => $invalid], $owner['token'], 422);
        }
        foreach (['enabled' => true, 'permissions' => ['task'], 'safetyRevision' => 0] as $key => $value) {
            $this->send('PATCH', $path, $remove + [$key => $value], $owner['token'], 422);
        }
        self::assertSame($permissions, $this->send('GET', '/guest/session', [], $guest)['permissions']);
        $this->send('PATCH', $path, ['enabled' => false], $owner['token']);
        $old = $this->safetyVersion($owner['token']);
        $disabled = $this->send('PATCH', $path, $remove, $owner['token']);
        self::assertSame('disabled', $disabled['state']);
        $this->send('PATCH', $path, ['enabled' => true, 'safetyRevision' => $old], $owner['token'], 409);
        $this->send('POST', '/guest/access', ['token' => $url], status: 403);
        $this->send('PATCH', $path, ['enabled' => true, 'safetyRevision' => $old + 1], $owner['token']);
        $next = $this->join($url);
        // A second tab removes a different type based on its original view.
        $link = $this->send('PATCH', $path, ['removePermissions' => ['message']], $owner['token']);
        self::assertSame(['reaction'], $link['permissions']);
        $last = $this->send('PATCH', $path, ['removePermissions' => ['reaction']], $owner['token']);
        self::assertSame('revoked', $last['state']);
        self::assertSame(0, $last['activeGuests']);
        $this->send('GET', '/guest/session', [], $next, 410);
        $this->send('POST', '/guest/access', ['token' => $url], status: 410);
        $this->send('PATCH', $path, $remove, $owner['token'], 410);
    }

    public function testLossOfRedisPreventsNewAdmissionButLeavesWithdrawalAndStopAvailable(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $generation = $this->online($device);
        [$one, $first] = $this->link($owner, $device);
        [, $second] = $this->link($owner, $device, ['maxConcurrent' => 2]);
        $a = $this->join($first);
        $b = $this->join($second);
        $pending = $this->send('POST', '/requests', $this->message(), $a, 201)['id'];
        $running = $this->send('POST', '/requests', $this->message(), $b, 201)['id'];
        $this->command($running, $device, $generation, 'claim');
        $this->command($running, $device, $generation, 'start');

        // Give just this kernel an unreachable Unix socket. Leave the shared test Redis running.
        $config = $this->s->config;
        $isolated = new Services(new Config(
            $config->origin, $config->dsn, $config->user, $config->password,
            'unix:///tmp/yr-unavailable-'.Secrets::id().'.sock', $config->socketListen, $config->production
        ));
        $healthy = $this->api;
        $this->api = new Api($isolated);
        $actor = $isolated->auth->identify($device['token']);
        $snapshot = fn () => $isolated->state->snapshot($actor, $generation);
        try {
            $this->send('GET', '/health', status: 503);
            $this->send('POST', '/socket/ticket', ['protocol' => 2], $device['token'], 503);
            $this->send('POST', '/guest/access', ['token' => $second], status: 503);
            $this->send('POST', '/requests', $this->message(), $b, 503);
            self::assertCount(2, $snapshot()['requests']);

            $this->send('DELETE', "/links/$one", [], $owner['token']);
            $this->send('GET', '/guest/session', [], $a, 410);
            self::assertSame([$running], array_column($snapshot()['requests'], 'id'));
            $stop = $this->send('POST', '/safety', ['action' => 'emergency_stop'], $device['token']);
            $state = $snapshot();
            self::assertTrue($state['paused'] && $state['linksSuspended']);
            self::assertSame($stop['safetyRevision'], $state['safetyRevision']);
            self::assertSame([], $state['requests']);
            self::assertSame([], $state['grants']);
            $this->send('GET', '/guest/session', [], $b, 410);
        } finally {
            $this->api = $healthy;
        }

        $this->send('GET', '/health');
        $this->send('POST', '/requests', $this->message(), $b, 410);
        $this->command($running, $device, $generation, 'complete', [], 409);
        self::assertSame(2, $this->s->db->value(
            "SELECT COUNT(*) FROM interactions WHERE id IN (?, ?) AND status = 'cancelled' AND config IS NULL",
            [$pending, $running]
        ));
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

    public function testVisitLimitSurvivesDepartureAndDifferentSourcesWithoutBlockingWithdrawal(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        [$id, $token] = $this->link($owner, $device, ['maxGuests' => 30]);
        [, $other] = $this->link($owner, $device);
        $visitors = [];
        for ($i = 0; $i < 30; ++$i) {
            $visitors[] = $this->join($token);
        }
        self::assertSame('guest_limit', $this->send('POST', '/guest/access', compact('token'), status: 409)['error']);
        $this->send('DELETE', '/guest/session', [], $visitors[0]);
        $reply = $this->call('POST', '/guest/access', compact('token'), headers: ['REMOTE_ADDR' => '192.0.2.35']);
        self::assertSame(429, $reply->getStatusCode());
        self::assertSame('rate_limited', Json::decode($reply->getContent())['error']);
        self::assertGreaterThan(0, (int) $reply->headers->get('Retry-After'));
        self::assertLessThanOrEqual(60, (int) $reply->headers->get('Retry-After'));
        self::assertSame(30, $this->s->db->value('SELECT COUNT(*) FROM guests WHERE link_id = ?', [$id]));
        self::assertSame(30, $this->s->db->value("SELECT COUNT(*) FROM audit WHERE subject_id = ? AND event = 'guest_joined'", [$id]));
        $this->send('GET', '/guest/session', [], $visitors[1]);
        $unaffected = $this->join($other);
        $this->send('DELETE', "/links/$id", [], $owner['token']);
        $this->send('GET', '/guest/session', [], $visitors[1], 410);
        $this->send('GET', '/guest/session', [], $unaffected);
    }

    public function testBothRollingVisitWindowsMustHaveSpaceForANewVisit(): void
    {
        $owner = $this->member();
        [$id, $token] = $this->link($owner, $this->enroll($owner));
        $now = time();
        for ($i = 0; $i < 179; ++$i) {
            $at = $now - ($i < 150 ? 1800 : 20);
            $this->s->db->execute('INSERT INTO guests (id, link_id, digest, created_at, expires_at, revoked_at)
                VALUES (?, ?, ?, ?, ?, ?)', [Secrets::id(), $id, Secrets::digest(Secrets::id()), $at, $at + 1800, $at + 1]);
        }
        $this->send('DELETE', '/guest/session', [], $this->join($token));
        $reply = $this->call('POST', '/guest/access', compact('token'));
        self::assertSame(429, $reply->getStatusCode());
        self::assertGreaterThan(1700, (int) $reply->headers->get('Retry-After'));
        self::assertLessThanOrEqual(1800, (int) $reply->headers->get('Retry-After'));
        $this->s->db->execute('UPDATE guests SET created_at = created_at - 60 WHERE link_id = ?', [$id]);
        $this->send('POST', '/guest/access', compact('token'), status: 429);
        $this->s->db->execute('UPDATE guests SET created_at = ? WHERE link_id = ? ORDER BY created_at LIMIT 1', [time() - 3600, $id]);
        $this->join($token);
    }

    public function testLiveRequestRemainsVisibleAheadOfHistoryAndGuestLists(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $this->online($device);
        [$linkId, $key] = $this->link($owner, $device, ['maxConcurrent'=>2,'maxRequests'=>20]);
        $guest = $this->join($key);
        $first = $this->send('POST','/requests', $this->message(), $guest, 201);
        $this->s->db->execute('UPDATE interactions SET created_at = created_at - 10 WHERE id = ?', [$first['id']]);
        for ($i = 0; $i < 16; ++$i) {
            $r = $this->send('POST','/requests', $this->message(), $guest, 201);
            $this->send('POST','/requests/'.$r['id'].'/cancel', [], $guest);
        }
        $panel = $this->send('GET','/guest/session', [], $guest);
        self::assertCount(15, $panel['requests']);
        self::assertSame($first['id'], $panel['requests'][0]['id']);
        self::assertSame($first['id'], $this->send('GET','/activity', [], $owner['token'])['interactions'][0]['id']);
        $this->send('DELETE','/guest/session', [], $this->join($key));
        self::assertSame($panel['sessionId'], $this->send('GET',"/links/$linkId/visits", [], $owner['token'])['visits'][0]['id']);
    }

    public function testOwnerCanEndExactlyOneGuestWithoutInterruptingOthers(): void
    {
        $owner = $this->member();
        $other = $this->member();
        $device = $this->enroll($owner);
        $this->online($device);
        [, $key] = $this->link($owner, $device, ['maxConcurrent'=>2]);
        $a = $this->join($key);
        $b = $this->join($key);
        $visit = $this->send('GET','/guest/session', [], $a)['sessionId'];
        $request = $this->send('POST','/requests', $this->message(), $a, 201);
        $this->send('POST','/requests', $this->message(), $b, 201);
        $url = '/guest-sessions/'.$visit;
        $this->send('DELETE', $url, [], $other['token'], 404);
        $this->send('DELETE', $url, [], $b, 403);
        $this->send('DELETE', $url, [], $owner['token']);
        $this->send('DELETE', $url, [], $owner['token']);
        $this->send('GET','/guest/session', [], $a, 410);
        $this->send('POST','/requests', $this->message(), $a, 410);
        self::assertSame('guest_removed', $this->s->db->value('SELECT reason FROM interactions WHERE id = ?', [$request['id']]));
        self::assertSame('requested', $this->send('GET','/guest/session', [], $b)['requests'][0]['status']);
        $this->send('DELETE','/guest/session', [], $b);
        self::assertSame(0, $this->send('GET','/links', [], $owner['token'])['links'][0]['activeGuests']);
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
        $this->command($request, $device, $generation, 'claim');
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

    public function testOnlyConfiguredEffectsAndNoClientSelectedBranch(): void
    {
        $owner = $this->member();
        $permissions = ['message', 'reaction'];
        $device = $this->enroll($owner, [...$permissions, 'sound']);
        $generation = $this->online($device);
        [, $key] = $this->link($owner, $device, compact('permissions'));
        $guest = $this->join($key);
        foreach (['random' => ['pool' => $permissions], 'points' => ['amount' => 5, 'label' => 'Test']] as $kind => $config) {
            $this->send('POST', '/requests', $this->message(compact('kind', 'config') + ['duration' => 5]), $guest, 422);
        }
        $this->send('POST', '/requests', $this->message([
            'kind'=>'sound', 'duration'=>5, 'config'=>['clip'=>'chime'],
        ]), $guest, 403);
        $config = ['symbol' => 'clap', 'motion' => 'solo', 'position' => 'bottom-right'];
        $request = $this->send('POST', '/requests', $this->message([
            'kind'=>'reaction', 'duration'=>6, 'config'=>$config,
        ]), $guest, 201);
        $id = $request['id'];
        self::assertFalse($request['randomized']);
        $snapshot = $this->s->state->snapshot($this->s->auth->identify($device['token']), $generation);
        self::assertEquals($config, $snapshot['requests'][0]['config']);
        $this->command($id, $device, $generation, 'claim');
        $this->command($id, $device, $generation, 'start');
        $this->command($id, $device, $generation, 'complete', ['selected' => 'sound'], 422);
        $this->command($id, $device, $generation, 'complete', ['awarded' => 5], 422);
        $done = $this->command($id, $device, $generation, 'complete', []);
        self::assertSame([], $done['result']);
        self::assertSame([], $this->send('GET', '/guest/session', [], $guest)['requests'][0]['result']);
        self::assertSame([], $this->send('GET', '/activity', [], $owner['token'])['interactions'][0]['result']);
    }

    public function testAutomaticOptInMustBeCurrentAndTheReceiverMustSupportIt(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $auth = $owner['token'];
        $share = ['deviceId'=>$device['id'], 'permissions'=>['message'], 'label'=>'Team', 'safetyRevision'=>$this->safetyVersion($auth)];
        foreach ([[], ['delivery'=>true], ['delivery'=>'manual']] as $invalid) {
            $this->send('POST', '/links', $share + $invalid, $auth, 422);
        }
        foreach ([[], ['protocol'=>1], ['protocol'=>'2'], ['protocol'=>3]] as $version) {
            self::assertSame('update_required', $this->send('POST', '/socket/ticket', $version, $device['token'], 409)['error']);
        }
        $this->send('POST', '/socket/ticket', ['protocol'=>2], $device['token']);
        $this->send('POST', '/safety', ['action'=>'emergency_stop'], $auth);
        self::assertSame('safety_changed', $this->send('POST', '/links', $share + ['delivery'=>'automatic'], $auth, 409)['error']);
        self::assertEmpty($this->send('GET', '/links', [], $auth)['links']);
    }

    public function testPermanentLinkCountsAcrossGuestsButEachVisitAndInteractionIsBounded(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        [$id, $token] = $this->link($owner, $device, ['expiresIn' => null, 'maxUses' => 2]);
        $first = $this->join($token);
        $second = $this->join($token);
        $this->send('POST', '/requests', $this->message(), $first, 409);
        $panel = $this->send('GET', '/guest/session', [], $first);
        self::assertSame(2, $panel['remainingUses']);
        self::assertLessThanOrEqual(time() + 1800, $panel['expiresAt']);
        $generation = $this->online($device);
        $request = $this->send('POST', '/requests', $this->message(), $first, 201);
        self::assertLessThanOrEqual(time() + 30, $request['deadline']);
        $this->send('POST', '/requests', $this->message(), $second, 409);
        $this->send('POST', '/requests/'.$request['id'].'/cancel', [], $first);
        self::assertSame(1, $this->send('GET', '/guest/session', [], $second)['remainingUses']);
        $last = $this->send('POST', '/requests', $this->message(), $second, 201)['id'];
        $this->command($last, $device, $generation, 'claim');
        $this->command($last, $device, $generation, 'start');
        self::assertSame(0, $this->send('GET', '/guest/session', [], $first)['remainingUses']);
        self::assertSame('link_used', $this->send('POST', '/requests', $this->message(), $first, 410)['error']);
        $this->send('POST', '/guest/access', compact('token'), status: 410);
        $link = $this->send('GET', '/links?view=current', [], $owner['token'])['links'][0];
        self::assertNull($link['expiresAt']);
        self::assertSame([2, 2, 'used'], [$link['uses'], $link['maxUses'], $link['state']]);
        $this->send('DELETE', "/links/$id", [], $owner['token']);
        self::assertSame('cancelled', $this->s->db->value('SELECT status FROM interactions WHERE id = ?', [$last]));
        $this->send('GET', '/guest/session', [], $second, 410);
    }

    public function testUnlimitedOpenLinkSupportsNarrowingAndRejectsConflictingLimits(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner, ['message', 'reaction']);
        $data = ['delivery' => 'automatic', 'safetyRevision' => $this->safetyVersion($owner['token']), 'deviceId' => $device['id'], 'permissions' => ['reaction', 'message'], 'label' => 'Open'];
        foreach ([['maxUses' => 0], ['maxUses' => 1001], ['maxUses' => 2, 'singleUse' => true],
            ['maxUses' => null, 'singleUse' => true], ['expiresIn' => 0], ['expiresIn' => 31536001]] as $bad) {
            $this->send('POST', '/links', $data + $bad, $owner['token'], 422);
        }
        $created = $this->send('POST', '/links', $data + ['maxUses' => null], $owner['token'], 201);
        self::assertNull($created['link']['expiresAt']);
        self::assertNull($created['link']['maxUses']);
        $guest = $this->join(parse_url($created['url'], PHP_URL_FRAGMENT));
        $path = '/links/'.$created['link']['id'];
        $this->send('PATCH', $path, ['removePermissions' => ['reaction']], $owner['token']);
        $panel = $this->send('GET', '/guest/session', [], $guest);
        self::assertNull($panel['remainingUses']);
        self::assertSame(['message'], $panel['permissions']);
        $this->send('PATCH', $path, ['enabled' => false], $owner['token']);
        $this->send('GET', '/guest/session', [], $guest, 410);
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
        $this->command($request['id'], $device, $generation, 'reject');
        $this->send('POST', '/guest/access', compact('token'), status: 410);
        $this->send('POST', '/requests', $this->message(), $guest, 410);
        self::assertSame('used', $this->send('GET', '/links', [], $owner['token'])['links'][0]['state']);
    }

    public function testDeviceStatusAndEmergencyReleaseAreIsolatedAcrossReceivers(): void
    {
        $owner = $this->member();
        $auth = $owner['token'];
        $first = $this->enroll($owner);
        $second = $this->enroll($owner);
        $generation = $this->online($first);
        $this->online($second);
        [, $key] = $this->link($owner, $first);
        [, $another] = $this->link($owner, $second);
        $visitor = $this->join($key);
        $peer = $this->join($another);
        $availability = '/availability';
        foreach ([$auth, $visitor] as $token) {
            $this->send('PATCH', $availability, ['availability'=>'dnd'], $token, 403);
        }
        $this->send('PATCH', $availability, ['availability'=>'unknown'], $first['token'], 422);
        $this->send('PATCH', $availability, ['availability'=>'away'], $first['token'], 422);
        $v = $this->safetyVersion($auth);
        $this->send('PATCH', $availability, ['availability'=>'away', 'safetyRevision'=>$v], $first['token']);
        $id = $this->send('POST', '/requests', $this->message(), $visitor, 201)['id'];
        $this->command($id, $first, $generation, 'claim');
        $this->command($id, $first, $generation, 'start');
        foreach (['dnd', 'offline'] as $setting) {
            $this->send('PATCH', $availability, ['availability'=>$setting], $first['token']);
            $this->send('POST', '/requests', $this->message(), $visitor, 409);
            self::assertFalse($this->send('GET', '/guest/session', [], $visitor)['online']);
            self::assertTrue($this->send('GET', '/guest/session', [], $peer)['online']);
            $this->send('PATCH', $availability, ['availability'=>'online', 'safetyRevision'=>$v], $first['token'], 409);
        }
        $this->command($id, $first, $generation, 'complete', [], 409);
        $this->send('PATCH', $availability, ['availability'=>'online', 'safetyRevision'=>$this->safetyVersion($auth)], $first['token']);
        $this->send('POST', '/safety', ['action'=>'emergency_stop'], $auth);
        foreach ([$auth, $first['token']] as $token) {
            foreach (['resume','enable_links'] as $action) {
                $this->send('POST', '/safety', ['action'=>$action, 'safetyRevision'=>$this->safetyVersion($auth)], $token);
            }
            $state = $this->s->state->snapshot($this->s->auth->identify($first['token']), $generation);
            self::assertSame($token === $auth, $state['paused']);
            self::assertSame($token === $auth, $state['linksSuspended']);
            self::assertSame([], $state['requests']);
        }
        self::assertTrue($this->send('GET', '/guest/session', [], $this->join($key))['online']);
        self::assertFalse($this->send('GET', '/guest/session', [], $this->join($another))['online']);
    }

    public function testDisableAndEmergencyStopCannotResurrectOldWork(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $this->online($device);
        [$id, $token] = $this->link($owner, $device);
        $guest = $this->join($token);
        $auth = $owner['token'];
        $this->send('PATCH', "/links/$id", ['enabled' => false], $auth);
        $enable = ['enabled' => true, 'safetyRevision' => $this->safetyVersion($auth, '/links')];
        $this->send('PATCH', "/links/$id", ['enabled' => false], $auth);
        $this->send('PATCH', "/links/$id", ['enabled' => true], $auth, 422);
        self::assertSame('safety_changed', $this->send('PATCH', "/links/$id", $enable, $auth, 409)['error']);
        $this->send('POST', '/guest/access', compact('token'), status: 403);
        $enable['safetyRevision'] = $this->safetyVersion($auth, '/links');
        $this->send('PATCH', "/links/$id", $enable, $auth);
        $this->send('GET', '/guest/session', [], $guest, 410);
        $guest = $this->join($token);
        $this->send('POST', '/requests', $this->message(), $guest, 201);
        $stop = $this->send('POST', '/safety', ['action' => 'emergency_stop'], $device['token']);
        self::assertSame(['paused' => true, 'linksSuspended' => true, 'safetyRevision' => $enable['safetyRevision'] + 2], $stop);
        $resume = $this->send('POST', '/safety', ['action' => 'resume', 'safetyRevision' => $stop['safetyRevision']], $owner['token']);
        $this->send('POST', '/guest/access', compact('token'), status: 403);
        $this->send('POST', '/safety', ['action' => 'enable_links', 'safetyRevision' => $resume['safetyRevision']], $owner['token']);
        $this->send('GET', '/guest/session', [], $guest, 410);
        self::assertSame('cancelled', $this->send('GET', '/activity', [], $owner['token'])['interactions'][0]['status']);
    }

    public function testOnlyLocalExpansionAndNoRestoringOldGrants(): void
    {
        $owner = $this->member();
        $friend = $this->member();
        $connection = $this->friends($friend, $owner);
        $initial = ['message','reaction','overlay'];
        $device = $this->enroll($owner, $initial);
        $url = '/devices/'.$device['id'];
        $this->grant($connection, $owner, $device, $initial);
        [, $key] = $this->link($owner, $device, ['permissions'=>$initial]);
        $guest = $this->join($key);
        $this->send('PATCH', $url, ['label'=>'Studio','permissions'=>['message']], $owner['token']);
        $this->send('PATCH', $url, ['label'=>'Studio','permissions'=>$initial], $owner['token'], 403);
        $this->send('PATCH', $url, ['previousPermissions'=>$initial, 'permissions'=>$initial], $device['token'], 409);
        $this->send('PATCH', $url, ['previousPermissions'=>['message'], 'permissions'=>$initial], $device['token']);
        $stored = $this->send('GET', '/me', [], $owner['token'])['devices'][0];
        self::assertSame($initial, $stored['permissions']);
        self::assertSame('Studio', $stored['label']);
        self::assertSame(['message'], $this->send('GET','/guest/session', [], $guest)['permissions']);
        $grants = $this->send('GET','/connections', [], $friend['token'])['connections'][0]['grants'];
        self::assertSame(['message'], $grants[0]['allowed']);
        $this->send('PATCH', $url, ['previousPermissions'=>$initial, 'permissions'=>[]], $device['token']);
        $this->send('GET', '/guest/session', [], $guest, 410);
        $this->send('POST','/guest/access',['token'=>$key], status:410);
        self::assertSame([], $this->send('GET','/connections', [], $friend['token'])['connections'][0]['grants']);
    }

    public function testDeviceRevocationAndPermissionChangesDuringExecution(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $generation = $this->online($device);
        [, $token] = $this->link($owner, $device);
        $guest = $this->join($token);
        $id = $this->send('POST', '/requests', $this->message(), $guest, 201)['id'];
        $this->command($id, $device, $generation, 'claim');
        $this->command($id, $device, $generation, 'start');
        $this->send('PATCH', '/devices/'.$device['id'], ['permissions' => [], 'label' => 'Laptop'], $owner['token']);
        $this->command($id, $device, $generation, 'complete', [], 409);
        $this->send('POST', '/requests', $this->message(), $guest, 410);
        $this->send('DELETE', '/devices/'.$device['id'], [], $owner['token']);
        $this->send('POST', '/requests', $this->message(), $guest, 401);
    }
}
