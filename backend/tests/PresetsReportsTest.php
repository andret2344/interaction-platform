<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

final class PresetsReportsTest extends ApiCase
{
    public function testPresetIsPrivateAndNeverChangesGrantsOrEnablesADevice(): void
    {
        $owner = $this->member();
        $friend = $this->member();
        $recipient = $this->enroll($owner, ['message','reaction']);
        $token = $owner['token'];
        $native = $recipient['accountToken'];
        $draft = ['label'=>'Break', 'permissions'=>['message']];
        $this->send('POST', '/presets', ['permissions'=>['random','reaction']] + $draft, $native, 422);
        $this->send('POST', '/presets', ['permissions'=>['invalid']] + $draft, $native, 422);
        $this->send('POST', '/presets', $draft, $recipient['token'], 403);
        $id = $this->send('POST', '/presets', $draft, $native, 201)['id'];
        $preset = $this->send('GET', '/presets', [], $token)['presets'][0];
        self::assertSame($draft['permissions'], $preset['permissions']);
        self::assertSame([], $this->send('GET', '/presets', [], $friend['token'])['presets']);
        $this->send('DELETE', "/presets/$id", [], $friend['token'], 404);
        $edit = ['label'=>'Bigger', 'permissions'=>['reaction','message','task'], 'revision'=>$preset['revision']];
        $this->send('PUT', "/presets/$id", $edit, $friend['token'], 409);
        $this->grant($this->friends($owner, $friend), $owner, $recipient, $preset['permissions']);
        $target = ['deviceId'=>$recipient['id'],'delivery'=>'automatic','safetyRevision'=>$this->safetyVersion($token),
            'singleUse'=>false];
        $this->send('POST', '/links', $target + ['presetId'=>$id] + $draft, $native, 422);
        $this->send('POST', '/links', $target + $draft, $native, 201);
        $this->send('PUT', "/presets/$id", $edit, $native);
        $this->send('PUT', "/presets/$id", $edit, $token, 409);
        $this->send('DELETE', "/presets/$id", [], $token);
        self::assertSame([], $this->send('GET', '/presets', [], $native)['presets']);
        self::assertSame(['message'], $this->send('GET', '/links', [], $token)['links'][0]['permissions']);
        self::assertSame(['message'], $this->send('GET', '/connections', [], $native)['connections'][0]['grants'][0]['allowed']);
        self::assertSame(['message','reaction'], $this->send('GET', '/me', [], $native)['devices'][0]['permissions']);
    }

    public function testRecipientReportStopsOneVisitWithoutRetainingThePayload(): void
    {
        $owner = $this->member();
        $device = $this->enroll($owner);
        $generation = $this->online($device);
        $token = $device['accountToken'];
        $issued = $this->send('POST', '/links', ['deviceId'=>$device['id'], 'permissions'=>['message'], 'label'=>'Guest',
            'delivery'=>'automatic', 'safetyRevision'=>$this->safetyVersion($token), 'singleUse'=>false,
            'maxGuests'=>2,'maxConcurrent'=>2], $token, 201);
        $exchange = ['token'=>parse_url($issued['url'], PHP_URL_FRAGMENT)];
        $first = $this->send('POST', '/guest/access', $exchange, status: 201)['token'];
        $second = $this->send('POST', '/guest/access', $exchange, status: 201)['token'];
        $id = $this->send('POST', '/requests', $this->message(), $first, 201)['id'];
        $this->command($id, $device, $generation, 'claim');
        $this->command($id, $device, $generation, 'start');
        $path = "/requests/$id/report";
        $body = ['category'=>'harassment'];
        $this->send('POST', $path, $body, $first, 403);
        $this->send('POST', $path, $body, $this->member()['token'], 404);
        $this->send('POST', $path, $body + ['text'=>'anything'], $token, 422);
        $this->send('POST', $path, $body, $token);
        $this->send('POST', $path, $body, $token);
        $this->send('GET', '/guest/session', [], $first, 410);
        $this->send('GET', '/guest/session', [], $second);
        $record = $this->s->db->one('SELECT r.*, i.status, i.config FROM interaction_reports r JOIN interactions i
            ON i.id = r.interaction_id WHERE i.id = ?', [$id]);
        self::assertSame(['interaction_id','category','reported_at','status','config'], array_keys($record));
        self::assertSame('cancelled', $record['status']);
        self::assertNull($record['config']);
        $this->send('DELETE', '/devices/'.$device['id'], [], $token);
        self::assertNull($this->s->db->one('SELECT 1 FROM interaction_reports WHERE interaction_id = ?', [$id]));
    }
}
