<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Maintenance\Retention;
use YoursRemotely\Support\{Json, Secrets};

final class ReportQueueTest extends ApiCase
{
    private function operator(array $args, int $status = 0): array
    {
        $process = proc_open([PHP_BINARY, dirname(__DIR__).'/bin/reports.php', ...$args],
            [1=>['pipe', 'w'], 2=>['pipe', 'w']], $pipes);
        self::assertIsResource($process);
        $output = stream_get_contents($pipes[1]);
        $error = stream_get_contents($pipes[2]);
        fclose($pipes[1]);
        fclose($pipes[2]);
        self::assertSame($status, proc_close($process));
        if ($status) {
            self::assertSame('', $output);
            self::assertNotSame('', $error);
            foreach ($args as $arg) self::assertFalse(strlen($arg) > 10 && str_contains($error, $arg));
            return [];
        }
        self::assertSame('', $error);
        return Json::decode($output);
    }

    public function testOperatorReviewsMinimalReferencesAfterHistoryDeletionAndClosesOnce(): void
    {
        $db = $this->s->db;
        self::assertSame(0, $db->value('SELECT COUNT(*) FROM users'), 'Requires an empty disposable test database.');
        $owner = $this->member();
        $sender = $this->member();
        $device = $this->enroll($owner);
        $this->online($device);
        $grantId = $this->grant($this->friends($owner, $sender), $owner, $device);
        $id = $this->send('POST', '/requests', $this->message(compact('grantId')), $sender['token'], 201)['id'];
        $this->send('POST', "/requests/$id/report", ['category'=>'unsafe'], $owner['token']);
        $this->send('POST', "/requests/$id/report", ['category'=>'other'], $device['accountToken']);
        $this->send('GET', '/reports', [], $owner['token'], 404);
        $this->send('DELETE', '/devices/'.$device['id'], [], $owner['token']);
        $page = $this->operator(['list']);
        self::assertNull($page['next']);
        self::assertCount(1, $page['reports']);
        self::assertSame([
            'interactionId'=>$id, 'category'=>'unsafe',
            'reportedAt'=>$db->value('SELECT reported_at FROM interaction_reports WHERE interaction_id = ?', [$id]),
            'reporterId'=>$owner['id'], 'senderId'=>$sender['id'], 'linkId'=>null,
        ], $page['reports'][0]);
        self::assertSame(['handled'=>true, 'changed'=>true], $this->operator(['handle', $id]));
        self::assertSame(['handled'=>true, 'changed'=>false], $this->operator(['handle', $id]));
        self::assertSame([], $this->operator(['list'])['reports']);
        self::assertFalse($db->value('SELECT 1 FROM blocks WHERE owner_id = ?', [$owner['id']]));
        $cleanup = new Retention($db);
        self::assertSame(0, $cleanup->run()['interaction_reports']);
        $db->execute('UPDATE interaction_reports SET reported_at = ? WHERE interaction_id = ?', [time()-30*86400, $id]);
        self::assertSame(1, $cleanup->run(true)['interaction_reports']);
        $this->operator(['handle', $id], 3);
    }

    public function testQueueBoundsPagesAndRejectsBadIdentifiersAndExpiredCases(): void
    {
        $db = $this->s->db;
        self::assertSame(0, $db->value('SELECT COUNT(*) FROM users'), 'Requires an empty disposable test database.');
        $owner = $this->member();
        $now = time();
        $link = Secrets::id();
        $ids = [];
        for ($i = 0; $i < 52; $i++) {
            $id = Secrets::id();
            if ($i < 51) $ids[] = $id;
            else $expired = $id;
            $db->execute('INSERT INTO interaction_reports (interaction_id,category,reported_at,reporter_id,link_id)
                VALUES (?,?,?,?,?)', [$id,'spam',$i < 51 ? $now : $now - 90*86400, $owner['id'],$link]);
        }
        $first = $this->operator(['list']);
        self::assertCount(50, $first['reports']);
        self::assertSame($link, $first['reports'][0]['linkId']);
        self::assertNull($first['reports'][0]['senderId']);
        $last = $this->operator(['list', $first['next']]);
        self::assertCount(1, $last['reports']);
        self::assertNull($last['next']);
        sort($ids, SORT_STRING);
        self::assertSame($ids, array_column([...$first['reports'], ...$last['reports']], 'interactionId'));
        $this->operator(['handle', $expired], 3);
        foreach ([[], ['list','invalid-cursor'], ['handle'], ['handle','invalid-identifier'],
            ['handle',$ids[0],'extra'], ['delete',$ids[0]]] as $bad) $this->operator($bad, 2);
        self::assertSame(0, $db->value('SELECT COUNT(*) FROM interaction_reports WHERE handled_at IS NOT NULL'));
        $this->send('DELETE', '/me', ['password'=>$owner['password']], $owner['token']);
        self::assertSame(0, $db->value('SELECT COUNT(*) FROM interaction_reports'));
    }
}
