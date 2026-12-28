<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Support\{Database, Fault, Secrets};

final class RealtimeChangeTest extends ApiCase
{
    private function revision(array $member): string
    {
        $actor = $this->s->auth->identify($member['token'], true);
        return $this->s->state->snapshot($actor, '')['revision'];
    }

    public function testBothParticipantsSeeChangesWithoutDisclosingContentOrAffectingAnUnrelatedUser(): void
    {
        $a = $this->member();
        $b = $this->member();
        $other = $this->member();
        $device = $this->enroll($a);
        $gen = $this->online($device);
        $grant = $this->grant($this->friends($a, $b), $a, $device);
        $before = [$this->revision($a), $this->revision($b), $this->revision($other)];
        $this->s->wakeups->take();
        $request = $this->send('POST', '/requests', $this->message(['grantId' => $grant]), $b['token'], 201);
        $hints = $this->s->wakeups->take();
        self::assertArrayHasKey(Secrets::digest($a['id']), $hints);
        self::assertArrayHasKey(Secrets::digest($b['id']), $hints);
        self::assertArrayNotHasKey($a['id'], $hints);
        self::assertArrayNotHasKey(Secrets::digest($other['id']), $hints);
        self::assertArrayNotHasKey(Secrets::digest($a['id']), $this->s->wakeups->take());
        $sent = [$this->revision($a), $this->revision($b)];
        self::assertNotSame($before[0], $sent[0]);
        self::assertNotSame($before[1], $sent[1]);
        $this->command($request['id'], $device, $gen, 'claim');
        $this->command($request['id'], $device, $gen, 'start');
        $this->command($request['id'], $device, $gen, 'complete', []);
        self::assertNotSame($sent[0], $this->revision($a));
        self::assertNotSame($sent[1], $this->revision($b));
        self::assertSame($before[2], $this->revision($other));
        $hints = $this->s->wakeups->take();
        self::assertCount(2, $hints, 'A set coalesces three changes for both participants.');
        self::assertSame([true], array_values(array_unique($hints)));
    }

    public function testInitialSessionHasTheMemberRevisionFromBeforeLoadingResources(): void
    {
        $member = $this->member();
        self::assertSame(['member' => null], $this->send('GET', '/auth/session'));
        $session = $this->send('GET', '/auth/session', [], $member['token']);
        self::assertSame($this->revision($member), $session['revision']);
        $this->send('POST', '/safety', ['action' => 'pause'], $member['token']);
        self::assertNotSame($this->revision($member), $session['revision']);
        self::assertSame($this->revision($member), $this->send('GET', '/auth/session', [], $member['token'])['revision']);
    }

    public function testOwnerRevisionTracksGuestExpiryEvenWhenNothingElseIsWritten(): void
    {
        $owner = $this->member();
        $other = $this->member();
        $device = $this->enroll($owner);
        $link = $this->send('POST', '/links', [
            'delivery' => 'automatic', 'safetyRevision' => $this->safetyVersion($owner['token']),
            'label' => 'Visit', 'deviceId' => $device['id'], 'permissions' => ['message'],
            'expiresIn' => 3600, 'singleUse' => false,
        ], $owner['token'], 201);
        $access = ['token' => parse_url($link['url'], PHP_URL_FRAGMENT)];
        $first = $this->send('POST', '/guest/access', $access, status: 201);
        $second = $this->send('POST', '/guest/access', $access, status: 201);
        $count = fn () => $this->send('GET', '/links', [], $owner['token'])['links'][0]['activeGuests'];
        self::assertSame(2, $count());
        $original = $this->revision($owner);
        $unrelated = $this->revision($other);
        // Move only the first expiry across the clock boundary without an audit write.
        $this->s->db->execute('UPDATE guests SET expires_at = ? WHERE id = ?', [time(), $first['sessionId']]);
        self::assertSame('link_expired', $this->send('GET', '/guest/session', [], $first['token'], 410)['error']);
        self::assertSame($second['sessionId'], $this->send('GET', '/guest/session', [], $second['token'])['sessionId']);
        self::assertSame(1, $count());
        $next = $this->revision($owner);
        self::assertNotSame($original, $next);
        self::assertSame($next, $this->revision($owner), 'An idle account should settle after the refresh.');
        self::assertSame($unrelated, $this->revision($other));
    }

    public function testOwnerRevisionTracksAnotherBrowserSessionTimingOut(): void
    {
        $owner = $this->member();
        $login = $this->call('POST', '/auth/login', ['handle' => $owner['handle'], 'password' => $owner['password']]);
        $second = $login->headers->getCookies()[0]->getValue();
        $sessions = fn () => $this->send('GET', '/me', [], $owner['token'])['sessions'];
        self::assertCount(2, $sessions());
        $before = $this->revision($owner);
        $this->s->db->execute('UPDATE sessions SET expires_at = ? WHERE digest = ?', [time(), Secrets::digest($second)]);
        $this->send('GET', '/me', [], $second, 401);
        self::assertCount(1, $sessions());
        self::assertNotSame($before, $this->revision($owner));
    }

    public function testNoticesAndRevisionRespectOuterTransactionRollback(): void
    {
        $member = $this->member();
        $id = $member['id'];
        $db = $this->s->db;
        $version = fn () => $db->value('SELECT revision FROM activity_versions WHERE owner_id = ?', [$id]);
        $initial = $version();
        $this->s->wakeups->take();
        try {
            $db->transaction(function () use ($db, $id) {
                $db->transaction(fn () => $db->audit($id, 'test_rollback'));
                self::assertArrayNotHasKey(Secrets::digest($id), $this->s->wakeups->take());
                throw new Fault('cancelled');
            });
            self::fail('Rollback failed');
        } catch (Fault $error) {
            self::assertSame('cancelled', $error->error);
        }
        self::assertSame($initial, $version());
        self::assertArrayNotHasKey(Secrets::digest($id), $this->s->wakeups->take());
        self::assertSame(0, $db->value("SELECT COUNT(*) FROM audit WHERE owner_id = ? AND event = 'test_rollback'", [$id]));
        $db->transaction(function () use ($db, $id) {
            $db->changed($id);
            $db->transaction(fn () => $db->changed($id));
        });
        self::assertSame($initial + 1, $version());
        self::assertArrayHasKey(Secrets::digest($id), $this->s->wakeups->take());
    }

    public function testACommittedAuditChangeSurvivesAnUnavailableNotificationChannel(): void
    {
        $member = $this->member();
        $id = $member['id'];
        $before = $this->revision($member);
        $attempts = 0;
        $db = new Database($this->s->config, static function () use (&$attempts) {
            ++$attempts;
            throw new \RuntimeException('Synthetic outage');
        });
        $db->transaction(function () use ($db, $id) {
            $db->lockUsers($id);
            $db->audit($id, 'test_notification');
        });
        self::assertSame(1, $attempts);
        self::assertNotSame($before, $this->revision($member));
        self::assertSame(1, $db->value("SELECT COUNT(*) FROM audit WHERE owner_id = ? AND event = 'test_notification'", [$id]));
    }
}
