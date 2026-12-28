<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Support\Secrets;

final class HandoffTest extends ApiCase
{
    private function invite(array $owner, array $extras = []): array
    {
        $result = $this->send('POST', '/invitations', $extras + ['kind'=>'friend', 'label'=>'Join'], $owner['token'], 201);
        $fragment = parse_url($result['url'], PHP_URL_FRAGMENT);
        $code = $this->send('POST', '/invitations/handoff', ['token'=>$fragment], status: 201);
        $key = 'handoff:launch:'.Secrets::digest($code['code']);
        self::assertSame('i:'.$result['invitation']['id'], $this->s->redis->get($key));
        self::assertGreaterThan(0, $this->s->redis->ttl($key));
        self::assertLessThanOrEqual(90, $this->s->redis->ttl($key));
        return [$code['code'], $result['invitation']['id'], $fragment];
    }

    public function testTheProtocolCarriesNoLinkAndOnlyOneDesktopCanAcceptAfterExplicitSignIn(): void
    {
        $owner = $this->member();
        [$code, $id, $token] = $this->invite($owner, ['maxUses'=>1]);
        $this->send('POST', '/handoffs/redeem', ['code'=>$token], status: 422);
        $this->send('POST', '/handoffs/redeem', ['code'=>$code, 'url'=>'invalid'], status: 422);
        $this->send('GET', '/me', [], $code, 401);
        $preview = $this->send('POST', '/handoffs/redeem', compact('code'));
        self::assertSame('friend', $preview['kind']);
        self::assertSame($owner['handle'], $preview['handle']);
        self::assertLessThanOrEqual(time()+600, $preview['validUntil']);
        self::assertIsInt($preview['serverTimeMs']);
        self::assertLessThan($preview['validUntil'] * 1000, $preview['serverTimeMs']);
        $this->send('POST', '/handoffs/redeem', compact('code'), status: 410);
        self::assertSame(0, $this->s->db->value('SELECT uses_count FROM invitation_links WHERE id = ?', [$id]));
        $recipient = $this->member();
        $device = $this->enroll($recipient, []);
        $body = ['ticket'=>$preview['ticket']];
        $this->send('POST', '/handoffs/accept', $body, status: 401);
        $this->send('POST', '/handoffs/accept', $body, $recipient['token'], 403);
        $this->send('POST', '/handoffs/accept', $body, $device['token'], 403);
        $result = $this->send('POST', '/handoffs/accept', $body, $device['accountToken']);
        self::assertTrue($result['joined']);
        self::assertSame(1, $this->s->db->value('SELECT uses_count FROM invitation_links WHERE id = ?', [$id]));
        self::assertSame('handoff_expired', $this->send('POST', '/handoffs/accept', $body, $device['accountToken'], 410)['error']);
        self::assertSame('link_used', $this->send('POST', '/invitations/handoff', compact('token'), status: 410)['error']);
        self::assertSame([], $this->send('GET', '/me', [], $recipient['token'])['devices'][0]['permissions']);
    }

    public function testExpirationAndRevocationAreCheckedAfterIssueAndAfterPreview(): void
    {
        $owner = $this->member();
        $device = $this->enroll($this->member(), []);
        [$code] = $this->invite($owner);
        $this->s->redis->del('handoff:launch:'.Secrets::digest($code));
        self::assertSame('handoff_expired', $this->send('POST', '/handoffs/redeem', compact('code'), status: 410)['error']);
        [$code, $id] = $this->invite($owner);
        $this->send('DELETE', '/invitations/'.$id, [], $owner['token']);
        self::assertSame('link_revoked', $this->send('POST', '/handoffs/redeem', compact('code'), status: 410)['error']);
        $group = $this->send('POST', '/shared-groups', ['label'=>'Study'], $owner['token'], 201)['id'];
        [$code, $id] = $this->invite($owner, ['kind'=>'group', 'groupId'=>$group, 'expiresIn'=>60]);
        $preview = $this->send('POST', '/handoffs/redeem', compact('code'));
        self::assertSame('Study', $preview['group']);
        self::assertSame($preview['expiresAt'], $preview['validUntil']);
        $this->send('DELETE', '/invitations/'.$id, [], $owner['token']);
        self::assertSame('link_revoked', $this->send('POST', '/handoffs/accept',
            ['ticket'=>$preview['ticket']], $device['accountToken'], 410)['error']);
        self::assertSame([], $this->send('GET', '/shared-groups', [], $device['accountToken'])['groups']);
    }

    public function testGuestHandoffSharesPinCheckedVisitUsageCancellationAndRevocation(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $this->online($device);
        $pin = (string)random_int(100000, 999999);
        $link = $this->send('POST', '/links', [
            'deviceId'=>$device['id'], 'label'=>'Guest', 'permissions'=>['message'], 'pin'=>$pin, 'maxGuests'=>1,
            'maxUses'=>2, 'safetyRevision'=>$this->safetyVersion($owner['token']), 'delivery'=>'automatic',
        ], $owner['token'], 201);
        $token = parse_url($link['url'], PHP_URL_FRAGMENT);
        $this->send('POST', '/guest/handoff', [], $token, 401);
        $this->send('POST', '/guest/handoff', [], $owner['token'], 403);
        $this->send('POST', '/guest/access', compact('token'), status: 401);
        $visit = $this->send('POST', '/guest/access', compact('token','pin'), status: 201);
        $guest = $visit['token'];
        $this->send('POST', '/guest/handoff', compact('pin'), $guest, 422);
        $code = $this->send('POST', '/guest/handoff', [], $guest, 201)['code'];
        $alias = $this->send('POST', '/handoffs/redeem', compact('code'));
        $this->send('POST', '/handoffs/redeem', compact('code'), status: 410);
        self::assertSame('guest', $alias['kind']);
        self::assertSame($visit['expiresAt'], $alias['expiresAt']);
        self::assertFalse(hash_equals($alias['token'], $guest));
        $this->send('GET', '/me', [], $alias['token'], 403);
        $this->send('POST', '/guest/handoff', [], $code, 401);
        $request = $this->send('POST', '/requests', $this->message(), $alias['token'], 201);
        $original = $this->send('GET', '/guest/session', [], $guest);
        self::assertSame($visit['sessionId'], $original['sessionId']);
        self::assertSame(1, $original['remainingUses']);
        self::assertSame($request['id'], $original['requests'][0]['id']);
        $this->send('POST', '/requests/'.$request['id'].'/cancel', [], $guest);
        $copy = $this->send('GET', '/guest/session', [], $alias['token']);
        self::assertSame('cancelled', $copy['requests'][0]['status']);
        self::assertSame($original['sessionId'], $copy['sessionId']);
        $code = $this->send('POST', '/guest/handoff', [], $guest, 201)['code'];
        $this->send('DELETE', '/guest-sessions/'.$visit['sessionId'], [], $owner['token']);
        $this->send('POST', '/handoffs/redeem', compact('code'), status: 410);
        foreach ([$guest, $alias['token']] as $credential) {
            $this->send('GET', '/guest/session', [], $credential, 410);
            $this->send('POST', '/requests', $this->message(), $credential, 410);
        }
    }

    public function testAStreamOfUnknownCodesIsRateLimited(): void
    {
        for ($i = 0; $i < 31; $i++) {
            $this->send('POST', '/handoffs/redeem', ['code'=>Secrets::token('h')], status: $i < 30 ? 410 : 429);
        }
    }
}
