<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

final class DesktopSessionTest extends ApiCase
{
    public function testAccountAndDeliveryCredentialsHaveDifferentAuthorityAndOneLifetime(): void
    {
        $owner = $this->desktopMember();
        $device = $owner['device'];
        $account = $device['accountToken'];
        $other = $this->enroll($owner);
        self::assertStringStartsWith('a_', $account);
        $me = $this->send('GET', '/me', [], $account);
        self::assertSame($device['id'], $me['sessionId']);
        self::assertCount(2, $me['devices']);
        $this->send('POST', '/socket/ticket', ['protocol'=>2], $account, 403);
        $this->send('POST', '/safety', ['action'=>'resume'], $account, 403);
        $this->send('GET', '/connections', [], $device['token'], 403);
        $this->send('POST', '/invitations', ['kind'=>'friend','label'=>'Friends'], $device['token'], 403);
        $this->send('POST', '/invitations', ['kind'=>'friend','label'=>'Friends'], $account, 201);
        $this->send('PATCH', '/devices/'.$device['id'], ['permissions'=>['message'], 'label'=>'Desk'], $account, 403);
        $this->send('PATCH', '/devices/'.$device['id'], ['permissions'=>[], 'label'=>'Desk'], $account);
        $otherTarget = ['delivery'=>'automatic','deviceId'=>$other['id'],'permissions'=>['message'],
            'safetyRevision'=>$me['safetyRevision'],'expiresIn'=>600];
        $this->send('POST', '/links', $otherTarget + ['label'=>'For guests','singleUse'=>false], $account, 403);
        $contact = $this->friends($owner, $this->member());
        $this->send('PUT', "/connections/$contact/permission", $otherTarget, $account, 403);
        $this->send('DELETE', '/devices/'.$device['id'], [], $owner['token']);
        foreach ([$account, $device['token']] as $invalid) {
            $this->send('GET', '/me', [], $invalid, 401);
        }
        $this->send('GET', '/me', [], $other['accountToken']);
    }

    public function testRevocationCancelsOnlyTheSubmittingSessionEvenDuringExecution(): void
    {
        $owner = $this->member();
        $sender = $this->member();
        $desktop = $this->enroll($sender, []);
        $target = $this->enroll($owner);
        $generation = $this->online($target);
        $grant = $this->grant($this->friends($owner, $sender), $owner, $target);
        $start = function (string $credential) use ($grant, $target, $generation) {
            $id = $this->send('POST', '/requests', $this->message(['grantId'=>$grant]), $credential, 201)['id'];
            $this->command($id, $target, $generation, 'claim');
            $this->command($id, $target, $generation, 'start');
            return $id;
        };
        $fromDesktop = $start($desktop['accountToken']);
        $fromBrowser = $start($sender['token']);
        $this->send('DELETE', '/devices/'.$desktop['id'], [], $sender['token']);
        $items = array_column($this->send('GET', '/activity', [], $owner['token'])['interactions'], 'status', 'id');
        self::assertSame('cancelled', $items[$fromDesktop]);
        self::assertSame('executing', $items[$fromBrowser]);
        $this->send('POST', '/auth/logout', [], $sender['token']);
        $items = array_column($this->send('GET', '/activity', [], $owner['token'])['interactions'], 'status', 'id');
        self::assertSame('cancelled', $items[$fromBrowser]);
        self::assertSame(0, $this->s->db->value('SELECT COUNT(*) FROM submission_origins WHERE interaction_id IN (?,?)',
            [$fromDesktop, $fromBrowser]));
    }
}
