<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Support\Secrets;

final class InvitationTest extends ApiCase
{
    private function invite(array $owner, ?string $group = null, array $fields = []): array
    {
        $body = $fields + ['kind'=>$group ? 'group' : 'friend', 'label'=>'An invitation'];
        if ($group) $body['groupId'] = $group;
        $result = $this->send('POST', '/invitations', $body, $owner['token'], 201);
        $url = $result['url'];
        $token = parse_url($url, PHP_URL_FRAGMENT);
        self::assertTrue(str_starts_with($url, $this->s->config->origin.'/invite#'.($group ? 'j_' : 'f_')));
        self::assertTrue(strlen($token) === 45);
        $list = $this->send('GET', '/invitations', [], $owner['token']);
        self::assertFalse(str_contains(json_encode($list, JSON_THROW_ON_ERROR), $token));
        self::assertSame($body['kind'], $this->send('POST', '/invitations/preview', compact('token'))['kind']);
        return $result['invitation'] + ['secret'=>compact('token')];
    }

    private function join(array $user, array $invite, int $status = 200): array
    {
        return $this->send('POST', '/invitations/accept', $invite['secret'], $user['token'], $status);
    }

    private function group(array $user): array
    {
        return $this->send('GET', '/shared-groups', [], $user['token'])['groups'][0];
    }

    public function testFriendLinkCompletesPendingInvitationButGrantsNothing(): void
    {
        $owner = $this->member();
        $friend = $this->member();
        $other = $this->member();
        $device = $this->enroll($owner);
        $link = $this->invite($owner, fields: ['maxUses'=>2]);
        self::assertNull($link['expiresAt']);
        $this->send('POST', '/invitations/accept', $link['secret'], status: 401);
        $this->send('POST', '/invitations/accept', $link['secret'], $device['token'], 403);
        $this->join($owner, $link, 409);
        $this->send('POST', '/connections', ['handle'=>$owner['handle']], $friend['token'], 201);
        self::assertTrue($this->join($friend, $link)['joined']);
        self::assertFalse($this->join($friend, $link)['joined']);
        $contact = $this->send('GET', '/connections', [], $friend['token'])['connections'][0];
        self::assertSame('friends', $contact['status']);
        self::assertSame([], $contact['grants']);
        $this->send('POST', '/requests', $this->message(['grantId'=>$link['id']]), $friend['token'], 403);
        $this->send('DELETE', '/invitations/'.$link['id'], [], $friend['token'], 404);
        $this->join($other, $link);
        $this->send('POST', '/invitations/preview', $link['secret'], status: 410);
        self::assertSame('link_used', $this->join($other, $link, 410)['error']);
        self::assertSame(2, $this->send('GET', '/invitations', [], $owner['token'])['invitations'][0]['uses']);
    }

    public function testRevocationExpiryBlockAndInvalidInputNeverConsumeAUse(): void
    {
        $owner = $this->member();
        $other = $this->member();
        $link = $this->invite($owner, fields: ['expiresIn'=>60]);
        self::assertGreaterThan(time(), $link['expiresAt']);
        $this->send('POST', '/blocks', ['handle'=>$owner['handle']], $other['token'], 201);
        $this->join($other, $link, 404);
        self::assertSame(0, $this->send('GET', '/invitations', [], $owner['token'])['invitations'][0]['uses']);
        $this->s->db->execute('UPDATE invitation_links SET expires_at = ? WHERE id = ?', [time(), $link['id']]);
        self::assertSame('link_expired', $this->join($other, $link, 410)['error']);
        $active = $this->invite($owner);
        $this->send('DELETE', '/invitations/'.$active['id'], [], $owner['token']);
        self::assertSame('link_revoked', $this->join($other, $active, 410)['error']);
        $this->send('POST', '/invitations/preview', ['token'=>Secrets::token('f')], status: 404);
        $this->send('POST', '/invitations/preview', ['token'=>Secrets::token('l')], status: 422);
        foreach ([['expiresIn'=>0], ['maxUses'=>0], ['groupId'=>Secrets::id()], ['permissions'=>['message']]] as $bad) {
            $this->send('POST', '/invitations', $bad + ['kind'=>'friend','label'=>'test'], $owner['token'], 422);
        }
    }

    public function testOnlyManagersIssueGroupLinksAndDemotionEndsTheDelegation(): void
    {
        $owner = $this->member();
        $admin = $this->member();
        $other = $this->member();
        $group = $this->send('POST','/shared-groups',['label'=>'Book club'], $owner['token'], 201)['id'];
        $link = $this->invite($owner, $group);
        $this->join($admin, $link);
        $roster = $this->group($admin);
        self::assertSame('member', $roster['role']);
        self::assertEmpty($roster['grants']);
        $member = $roster['members'][1]['id'];
        $this->send('POST','/invitations', ['kind'=>'group','groupId'=>$group,'label'=>'Denied'], $admin['token'], 403);
        $this->send('DELETE','/invitations/'.$link['id'], [], $admin['token'], 403);
        $this->send('DELETE',"/shared-groups/$group", [], $admin['token'], 403);
        $manage = ['action'=>'admin','memberId'=>$member];
        $this->send('PATCH',"/shared-groups/$group", $manage, $admin['token'], 403);
        $this->send('PATCH',"/shared-groups/$group", $manage, $owner['token']);
        $delegated = $this->invite($admin, $group, ['maxUses'=>1]);
        $this->send('PATCH',"/shared-groups/$group", ['action'=>'member'] + $manage, $owner['token']);
        self::assertSame('link_revoked', $this->join($other, $delegated, 410)['error']);
        $this->join($other, $link);
        self::assertCount(3, $this->group($other)['members']);
        self::assertEmpty($this->send('GET', '/connections', [], $other['token'])['connections']);
    }

    public function testSnapshotGrantCannotExpandOnJoinAndLeavingTerminatesDelivery(): void
    {
        $owner = $this->member();
        $sender = $this->member();
        $other = $this->member();
        $group = $this->send('POST','/shared-groups',['label'=>'Team'], $owner['token'], 201)['id'];
        $link = $this->invite($owner, $group);
        $this->join($sender, $link);
        $device = $this->enroll($owner);
        $gen = $this->online($device);
        $member = $this->group($sender)['members'][1]['id'];
        $policy = ['delivery'=>'automatic', 'deviceId'=>$device['id'], 'permissions'=>['message'], 'memberIds'=>[$member],
            'safetyRevision'=>$this->safetyVersion($owner['token']), 'expiresIn'=>600];
        $path = "/shared-groups/$group/permission";
        $this->send('PUT', $path, ['permissions'=>['sound']] + $policy, $owner['token'], 403);
        $this->send('PUT', $path, $policy, $owner['token']);
        $grant = $this->group($sender)['grants'][0];
        self::assertFalse($grant['allowFlows']);
        $this->join($other, $link);
        self::assertEmpty($this->group($other)['grants']);
        $payload = $this->message(['grantId'=>$grant['id']]);
        $this->send('POST','/requests',$payload,$other['token'], 403);
        $id = $this->send('POST','/requests',$payload,$sender['token'], 201)['id'];
        $snapshot = $this->s->state->snapshot($this->s->auth->identify($device['token']), $gen);
        self::assertSame([$grant['id']], array_column($snapshot['grants'], 'id'));
        $this->command($id, $device, $gen, 'claim');
        $this->command($id, $device, $gen, 'start');
        $this->send('PATCH',"/shared-groups/$group", ['action'=>'remove','memberId'=>$member], $sender['token']);
        self::assertSame('cancelled', $this->s->db->value('SELECT status FROM interactions WHERE id = ?', [$id]));
        $this->join($sender, $link);
        self::assertEmpty($this->group($sender)['grants']);
        $this->send('PUT', $path, ['safetyRevision'=>$this->safetyVersion($owner['token'])] + $policy, $owner['token'], 409);
        $this->send('POST','/requests',$this->message(['grantId'=>$grant['id']]),$sender['token'], 403);
    }
}
