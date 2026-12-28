<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Maintenance\Retention;
use YoursRemotely\Support\{Json, Secrets};

final class RetentionTest extends ApiCase
{
    public function testPruningAnExpiredDeviceDoesNotSetALifetimeOnPermanentLinks(): void
    {
        $db = $this->s->db;
        self::assertSame(0, $db->value('SELECT COUNT(*) FROM users'), 'Requires an empty disposable test database.');
        $cleanup = new Retention($db);
        $owner = $this->member();
        $visitor = $this->member();
        $device = $this->enroll($owner);
        $old = time() - 150 * 86400;
        $link = $this->send('POST', '/links', [
            'delivery'=>'automatic', 'safetyRevision'=>$this->safetyVersion($owner['token']),
            'label'=>'Keep', 'deviceId'=>$device['id'], 'permissions'=>['message'], 'maxUses'=>null,
        ], $owner['token'], 201);
        $invite = ['kind'=>'friend', 'label'=>'Meet'];
        $limited = $this->send('POST', '/invitations', $invite + ['maxUses'=>1], $owner['token'], 201);
        $unlimited = $this->send('POST', '/invitations', $invite, $owner['token'], 201);
        $this->send('POST', '/invitations/accept', ['token'=>parse_url($limited['url'], PHP_URL_FRAGMENT)], $visitor['token']);
        $db->execute('UPDATE invitation_links SET created_at = ? WHERE owner_id = ?', [$old, $owner['id']]);
        $db->execute('UPDATE open_links SET created_at = ? WHERE owner_id = ?', [$old, $owner['id']]);
        $db->execute('UPDATE devices SET created_at = ?, expires_at = ? WHERE id = ?', [$old, $old+90*86400, $device['id']]);
        $before = $cleanup->run();
        self::assertSame(1, $before['invitation_links']);
        self::assertSame(0, $before['devices']);
        self::assertSame($before, $cleanup->run(true));
        $this->send('POST', '/invitations/preview', ['token'=>parse_url($unlimited['url'], PHP_URL_FRAGMENT)]);
        $this->send('POST', '/invitations/preview', ['token'=>parse_url($limited['url'], PHP_URL_FRAGMENT)], status:404);
        $guest = $this->send('POST', '/guest/access', ['token'=>parse_url($link['url'], PHP_URL_FRAGMENT)], status:201);
        self::assertFalse($this->send('GET', '/guest/session', [], $guest['token'])['online']);
        $this->send('GET', '/me', [], $device['accountToken'], 401);
        $db->execute('UPDATE open_links SET revoked_at = ? WHERE id = ?', [$old+100*86400, $link['link']['id']]);
        $before = $cleanup->run();
        self::assertSame(1, $before['devices']);
        self::assertSame($before, $cleanup->run(true));
        self::assertSame(0, $db->value('SELECT COUNT(*) FROM devices WHERE owner_id = ?', [$owner['id']]));
    }

    public function testDryRunPruningAndDataThatMustSurvive(): void
    {
        $db = $this->s->db;
        self::assertSame(0, $db->value('SELECT COUNT(*) FROM users'),
            'Run retention tests in a separate, empty test database. Cleanup was not started.');
        $cleanup = new Retention($db);
        $owner = $this->member();
        $contact = $this->member();
        $other = $this->member();
        $device = $this->enroll($owner, ['message','task']);
        $generation = $this->online($device);
        $old = time() - 31 * 86400;
        $ownerId = $owner['id'];
        $auth = $owner['token'];
        $connectionId = $this->friends($owner, $contact);
        $permission = $this->send('PUT', "/connections/$connectionId/permission", [
            'delivery' => 'automatic',
            'deviceId'=>$device['id'], 'permissions'=>['message','task'], 'expiresIn'=>600, 'allowFlows'=>true, 'safetyRevision'=>$this->safetyVersion($auth),
        ], $auth);
        $this->send('POST','/connections',['handle'=>$other['handle']], $auth, 201);
        $db->execute('UPDATE connections SET created_at = ? WHERE low_id = ? OR high_id = ?', [$old, $ownerId, $ownerId]);
        $db->execute('UPDATE sessions SET expires_at = ? WHERE user_id = ?', [time()-10, $other['id']]);

        $link = $this->send('POST', '/links', [
            'delivery' => 'automatic', 'safetyRevision' => $this->safetyVersion($auth),
            'deviceId'=>$device['id'], 'label'=>'Keep access record', 'pin'=>'8243',
            'permissions'=>['message'], 'expiresIn'=>600, 'singleUse'=>false,
        ], $auth, 201);
        $guest = $this->send('POST','/guest/access', [
            'token'=>parse_url($link['url'], PHP_URL_FRAGMENT), 'pin'=>'8243',
        ], status:201);
        $id = $this->send('POST','/requests', $this->message(), $guest['token'], 201)['id'];
        $this->command($id, $device, $generation, 'reject');
        $this->send('POST', "/requests/$id/report", ['category'=>'unsafe'], $auth);
        $db->execute('UPDATE interaction_reports SET reported_at = ? WHERE interaction_id = ?', [$old, $id]);
        $this->send('DELETE','/links/'.$link['link']['id'], [], $auth);
        $db->execute('UPDATE interactions SET updated_at = ? WHERE id = ?', [$old, $id]);

        $graph = Json::decode(file_get_contents(dirname(__DIR__,2).'/contracts/examples/water-break.json'));
        $flow = $this->send('POST','/flows',['label'=>'Keep template', 'definition'=>$graph], $contact['token'], 201);
        $run = $this->send('POST','/flows/'.$flow['id'].'/run', [
            'grantId'=>$permission['id'], 'revision'=>$flow['revision'], 'requestId'=>Secrets::id(),
        ], $contact['token'], 201);
        $this->send('POST','/flow-runs/'.$run['id'].'/stop', [], $auth);
        $db->execute('UPDATE flow_runs SET updated_at = ? WHERE id = ?', [$old, $run['id']]);
        $db->execute('UPDATE permissions SET expires_at = ? WHERE id = ?', [time()-1, $permission['id']]);
        $db->execute('INSERT INTO ledger (owner_id,source,source_id,points,label,created_at) VALUES (?,?,?,?,?,?)',
            [$ownerId, 'manual', Secrets::digest(Secrets::id()), 4, 'Personal credit', $old]);
        $db->execute('UPDATE audit SET occurred_at = ? WHERE owner_id = ? AND event = ?', [time()-91*86400, $ownerId, 'registered']);
        $second = $this->enroll($owner);
        $db->execute('UPDATE devices SET expires_at = ? WHERE id = ?', [$old, $second['id']]);
        $before = $cleanup->run();
        foreach (['permissions','interactions','devices','connections','sessions','flow_runs','audit','pin_hashes'] as $name) {
            self::assertGreaterThanOrEqual(1, $before[$name], $name);
        }
        self::assertIsString($db->value('SELECT pin_hash FROM open_links WHERE id = ?', [$link['link']['id']]));
        self::assertSame($before, $cleanup->run(true));
        foreach (['interactions','transitions','flow_runs','flow_launches','flow_events','permissions','flow_permissions'] as $table) {
            self::assertSame(0, $db->value("SELECT COUNT(*) FROM $table"), $table);
        }
        self::assertSame(1, $db->value('SELECT COUNT(*) FROM connections WHERE id = ?', [$connectionId]));
        self::assertSame(1, $db->value('SELECT COUNT(*) FROM devices WHERE owner_id = ?', [$ownerId]));
        self::assertNull($db->value('SELECT pin_hash FROM open_links WHERE id = ?', [$link['link']['id']]));
        self::assertSame(1, $db->value('SELECT COUNT(*) FROM guests WHERE id = ?', [$guest['sessionId']]));
        self::assertSame(4, $this->send('GET','/rewards', [], $auth)['balance']);
        $this->send('GET','/flows/'.$flow['id'], [], $contact['token']);
        $this->send('GET','/me', [], $other['token'], 401);
        self::assertSame(0, array_sum($cleanup->run(true)));
        $db->execute('UPDATE open_links SET revoked_at = ? WHERE id = ?', [$old, $link['link']['id']]);
        $db->execute('UPDATE guests SET revoked_at = ? WHERE id = ?', [$old, $guest['sessionId']]);
        $counts = $cleanup->run(true);
        self::assertSame(1, $counts['guests']);
        self::assertSame(1, $counts['open_links']);
        // The entire visit and interaction history has gone. An unhandled case remains actionable.
        self::assertSame(1, $db->value('SELECT COUNT(*) FROM interaction_reports WHERE interaction_id = ?', [$id]));
        $db->execute('UPDATE interaction_reports SET reported_at = ? WHERE interaction_id = ?', [time()-90*86400, $id]);
        self::assertSame(1, $cleanup->run()['interaction_reports']);
        self::assertSame(1, $cleanup->run(true)['interaction_reports']);
        self::assertSame(0, $cleanup->run()['interaction_reports']);
    }
}
