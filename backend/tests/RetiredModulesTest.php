<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

final class RetiredModulesTest extends ApiCase
{
    public function testRemovedFeaturesCannotBeReenabledOrReplayed(): void
    {
        $member = $this->member();
        $token = $member['token'];
        $profile = $this->send('GET', '/me', [], $token);
        self::assertArrayNotHasKey('rewardsEnabled', $profile);
        $edit = ['displayName' => 'Tester', 'locale' => 'en'];
        $this->send('PATCH', '/me', $edit + ['rewardsEnabled' => true, 'safetyRevision' => $profile['safetyRevision']], $token, 422);
        self::assertSame($profile['safetyRevision'], $this->send('PATCH', '/me', $edit, $token)['safetyRevision']);
        foreach (['/rewards', '/rewards/transactions', '/rewards/points'] as $path) {
            $this->send('GET', $path, [], $token, 404);
            $this->send('POST', $path, ['amount' => 3], $token, 404);
        }
        foreach (['points','random'] as $kind) {
            $this->send('POST', '/presets', ['label'=>'Old', 'permissions'=>['message', $kind]], $token, 422);
        }
        self::assertSame(0, $this->s->db->value("SELECT COUNT(*) FROM information_schema.tables
            WHERE table_schema = DATABASE() AND table_name IN ('ledger','rewards')"));
        self::assertSame(0, $this->s->db->value("SELECT COUNT(*) FROM information_schema.columns
            WHERE table_schema = DATABASE() AND table_name = 'users' AND column_name = 'rewards_enabled'"));
    }
}
