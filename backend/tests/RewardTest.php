<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Support\Secrets;

final class RewardTest extends ApiCase
{
    private function opt(array $member, bool $enabled): void
    {
        $fields = ['displayName' => 'Tester', 'locale' => 'en', 'rewardsEnabled' => $enabled];
        if ($enabled) $fields['safetyRevision'] = $this->safetyVersion($member['token']);
        $this->send('PATCH', '/me', $fields, $member['token']);
    }

    public function testDisplayChangesAndLateOptInCannotUndoWithdrawal(): void
    {
        $m = $this->member();
        $token = $m['token'];
        $profile = ['displayName' => 'Tester', 'locale' => 'pl'];
        $enable = $profile + ['rewardsEnabled' => true];
        $this->send('PATCH', '/me', $enable, $token, 422);
        $enable['safetyRevision'] = $this->safetyVersion($token);
        $optIn = $this->send('PATCH', '/me', $enable, $token);
        self::assertTrue($optIn['rewardsEnabled']);
        $edit = $this->send('PATCH', '/me', $profile, $token);
        self::assertTrue($edit['rewardsEnabled']);
        self::assertSame($optIn['safetyRevision'], $edit['safetyRevision']);
        $this->opt($m, false);
        $stale = ['displayName' => 'Stale', 'safetyRevision' => $edit['safetyRevision']] + $enable;
        self::assertSame('safety_changed', $this->send('PATCH', '/me', $stale, $token, 409)['error']);
        self::assertSame('Tester', $this->send('GET', '/me', [], $token)['displayName']);
        self::assertFalse($this->send('PATCH', '/me', $profile, $token)['rewardsEnabled']);
        $stale['safetyRevision'] = $this->safetyVersion($token);
        $this->opt($m, false);
        $this->send('PATCH', '/me', $stale, $token, 409);
        $this->opt($m, true);
        self::assertTrue($this->send('GET', '/me', [], $token)['rewardsEnabled']);
    }

    public function testVoluntaryLedgerReplayCostChangesAndIsolation(): void
    {
        $a = $this->member();
        $b = $this->member();
        $token = $a['token'];
        $add = ['requestId' => Secrets::id(), 'amount' => 80, 'label' => 'Practiced piano'];
        $reward = ['label' => 'A film night', 'achievement' => false, 'cost' => 20];
        $this->send('POST', '/rewards/points', $add, $token, 403);
        $this->send('POST', '/rewards', $reward, $token, 403);
        $this->opt($a, true);
        $this->opt($b, true);
        $this->send('POST', '/rewards/points', ['amount' => -5] + $add, $token, 422);
        $this->send('POST', '/rewards/points', ['ownerId' => $b['id']] + $add, $token, 422);
        $item = $this->send('POST', '/rewards', $reward, $token, 201);
        $path = '/rewards/'.$item['id'];
        $claim = ['requestId' => Secrets::id(), 'version' => $item['version']];
        $this->send('POST', $path.'/claim', $claim, $token, 409);
        $this->send('POST', $path.'/claim', $claim, $b['token'], 404);
        $this->send('DELETE', $path, [], $b['token'], 404);
        self::assertSame(80, $this->send('POST', '/rewards/points', $add, $token, 201)['balance']);
        $this->send('POST', '/rewards/points', $add, $token, 409);
        $changed = $this->send('PUT', $path, ['version' => $item['version'], 'cost' => 25] + $reward, $token);
        self::assertSame('reward_changed', $this->send('POST', $path.'/claim', $claim, $token, 409)['error']);
        $claim['version'] = $changed['version'];
        $totals = $this->send('POST', $path.'/claim', $claim, $token);
        self::assertSame(['balance' => 55, 'earned' => 80], $totals);
        $this->send('POST', $path.'/claim', $claim, $token, 409);
        $badge = $this->send('POST', '/rewards', ['achievement' => true, 'cost' => 80, 'label' => 'First milestone'], $token, 201);
        $unlock = ['requestId' => Secrets::id(), 'version' => $badge['version']];
        $endpoint = '/rewards/'.$badge['id'].'/claim';
        self::assertSame($totals, $this->send('POST', $endpoint, $unlock, $token));
        $this->send('POST', $endpoint, $unlock, $token, 409);
        $summary = $this->send('GET', '/rewards', [], $token);
        self::assertSame([0, -25, 80], array_column($summary['entries'], 'points'));
        self::assertTrue($summary['rewards'][1]['claimed']);
        $this->send('POST', $endpoint, ['version' => $summary['rewards'][1]['version']] + $unlock, $token, 409);
        $this->opt($a, false);
        $this->send('DELETE', $path, [], $token);
        self::assertSame(55, $this->send('GET', '/rewards', [], $token)['balance']);
        self::assertSame([], $this->send('GET', '/rewards', [], $b['token'])['entries']);
        $this->send('POST', '/rewards/points', $add, $token, 403);
    }

    public function testOnlyAcceptedCompletionsCanCreditAndOptOutStopsPendingWork(): void
    {
        $a = $this->member();
        $b = $this->member();
        $connection = $this->friends($b, $a);
        $d = $this->enroll($a, ['points']);
        $gen = $this->online($d);
        $this->send('PUT', "/connections/$connection/permission",
            ['delivery' => 'automatic', 'deviceId' => $d['id'], 'permissions' => ['points'], 'expiresIn' => 120, 'safetyRevision' => 0], $a['token'], 403);
        $this->opt($a, true);
        $grantId = $this->grant($connection, $a, $d, ['points']);
        $payload = $this->message(['grantId' => $grantId, 'kind' => 'points', 'config' => ['label' => 'A small win', 'amount' => 15]]);
        $first = $this->send('POST', '/requests', $payload, $b['token'], 201);
        $this->command($first['id'], $d, $gen, 'claim');
        $this->command($first['id'], $d, $gen, 'start');
        $this->command($first['id'], $d, $gen, 'complete', ['awarded' => 100], 422);
        $this->command($first['id'], $d, $gen, 'complete', []);
        $this->command($first['id'], $d, $gen, 'complete', [], 409);
        $second = $this->send('POST', '/requests', ['requestId' => Secrets::id()] + $payload, $b['token'], 201);
        $this->opt($a, false);
        $this->command($second['id'], $d, $gen, 'claim', null, 409);
        $this->send('POST', '/requests', ['requestId' => Secrets::id()] + $payload, $b['token'], 403);
        $this->opt($a, true);
        $this->send('POST', '/requests', ['requestId' => Secrets::id()] + $payload, $b['token'], 403);
        self::assertSame(15, $this->send('GET', '/rewards', [], $a['token'])['balance']);
        self::assertSame(0, $this->send('GET', '/rewards', [], $b['token'])['balance']);
    }

    public function testHistoryUsesStableCursorAndAccountDeletionRemovesAllEntries(): void
    {
        $account = $this->member();
        $this->opt($account, true);
        for ($i = 1; $i <= 51; $i++) {
            $this->s->db->execute(
                "INSERT INTO ledger (owner_id, source, source_id, points, label, created_at) VALUES (?, 'manual', ?, 1, 'Practice', ?)",
                [$account['id'], Secrets::id(), time()]
            );
        }
        $token = $account['token'];
        $summary = $this->send('GET', '/rewards', [], $token);
        self::assertSame(51, $summary['balance']);
        self::assertCount(50, $summary['entries']);
        $last = $this->send('GET', '/rewards/transactions?before='.$summary['next'], [], $token);
        self::assertCount(1, $last['entries']);
        self::assertNull($last['next']);
        $this->send('GET', '/rewards/transactions?before=bad', [], $token, 422);
        $this->send('DELETE', '/me', ['password' => $account['password']], $token);
        self::assertSame(0, $this->s->db->value('SELECT COUNT(*) FROM ledger WHERE owner_id = ?', [$account['id']]));
    }
}
