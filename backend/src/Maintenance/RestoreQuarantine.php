<?php
declare(strict_types=1);

namespace YoursRemotely\Maintenance;

use YoursRemotely\Delivery\Lifecycle;
use YoursRemotely\Support\Database;

/** Revoke access on an offline copy after replaying the authoritative recovery log. */
final readonly class RestoreQuarantine
{
    // Historical records remain visible until normal retention. A retired marker can
    // never equal a bearer digest, even if a clock correction makes an expiry look current.
    private const DEVICE = "digest <> CONCAT('retired-', id) OR generation IS NOT NULL OR live_until <> 0 OR JSON_LENGTH(permissions) > 0";
    private const LINK = "digest <> CONCAT('retired-', id) OR enabled OR revoked_at IS NULL OR pin_hash IS NOT NULL";
    private const VISIT = "g.digest <> CONCAT('retired-', g.id) OR g.revoked_at IS NULL";
    private const USER = 'NOT paused OR NOT links_suspended OR rewards_enabled';

    private Lifecycle $life;

    public function __construct(private Database $db)
    {
        $this->life = new Lifecycle($db);
    }

    /** @return array<string,int> Aggregate counts only. */
    public function pending(): array
    {
        $rules = [
            'users' => self::USER, 'sessions' => '1', 'permissions' => '1', 'connections' => 'accepted_at IS NULL',
            'interactions' => Lifecycle::ACTIVE, 'flow_runs' => "status = 'running'",
            'open_links' => self::LINK, 'account_codes' => '1', 'desktop_accounts' => '1',
            'group_grants' => '1', 'invitation_links' => 'revoked_at IS NULL',
        ];
        $counts = [];
        foreach ($rules as $table => $where) {
            $counts[$table] = (int) $this->db->value("SELECT COUNT(*) FROM $table WHERE $where");
        }
        $counts['guests'] = (int) $this->db->value('SELECT COUNT(*) FROM guests g WHERE '.self::VISIT);
        $counts['devices'] = (int) $this->db->value('SELECT COUNT(*) FROM devices WHERE '.self::DEVICE.' OR expires_at > ?', [time()]);
        return $counts;
    }

    /** One transaction per owner bounds memory and permits retry after interruption. */
    public function apply(): array
    {
        $after = '';
        while ($rows = $this->db->all('SELECT id FROM users WHERE id > ? ORDER BY id LIMIT 100', [$after])) {
            foreach ($rows as $row) {
                $after = $row['id'];
                $this->withdraw($after);
            }
        }
        $remaining = $this->pending();
        if (array_sum($remaining) !== 0) {
            throw new \RuntimeException('Unexpected remaining access');
        }
        return $remaining;
    }

    public function withdraw(string $owner): void
    {
        $db = $this->db;
        $db->transaction(function () use ($db, $owner) {
            $db->lockUsers($owner);
            $now = time();
            $changed = $db->execute('UPDATE users SET paused = 1, links_suspended = 1, rewards_enabled = 0
                WHERE id = ? AND ('.self::USER.')', [$owner]);
            $changed += $db->execute('DELETE FROM sessions WHERE user_id = ?', [$owner]);
            $changed += $db->execute('DELETE FROM desktop_accounts WHERE device_id IN (SELECT id FROM devices WHERE owner_id = ?)', [$owner]);
            $changed += $db->execute('DELETE FROM account_codes WHERE owner_id = ?', [$owner]);
            $changed += $db->execute('DELETE FROM group_grants WHERE owner_id = ?', [$owner]);
            $changed += $db->execute('UPDATE invitation_links SET revoked_at = ? WHERE owner_id = ? AND revoked_at IS NULL', [$now, $owner]);
            $changed += $db->execute('DELETE FROM permissions WHERE owner_id = ?', [$owner]);
            $changed += $db->execute('DELETE FROM connections WHERE accepted_at IS NULL AND (low_id = ? OR high_id = ?)',
                [$owner, $owner]);
            $changed += $db->execute("UPDATE devices SET generation = NULL, live_until = 0,
                digest = CONCAT('retired-', id), permissions = JSON_ARRAY(), expires_at = LEAST(expires_at, ?)
                WHERE owner_id = ? AND (".self::DEVICE.' OR expires_at > ?)', [$now, $owner, $now]);
            $changed += $db->execute("UPDATE guests g JOIN open_links l ON l.id = g.link_id
                SET g.revoked_at = COALESCE(g.revoked_at, ?), g.digest = CONCAT('retired-', g.id)
                WHERE l.owner_id = ? AND (".self::VISIT.')', [$now, $owner]);
            $changed += $db->execute("UPDATE open_links SET revoked_at = COALESCE(revoked_at, ?), enabled = 0,
                pin_hash = NULL, digest = CONCAT('retired-', id) WHERE owner_id = ? AND (".self::LINK.')', [$now, $owner]);
            if (!$changed && !$db->value('SELECT 1 FROM interactions WHERE owner_id = ? AND '.Lifecycle::ACTIVE.' LIMIT 1', [$owner])
                && !$db->value("SELECT 1 FROM flow_runs WHERE owner_id = ? AND status = 'running' LIMIT 1", [$owner])) return;

            $this->life->stop('owner_id = ?', [$owner], 'service_restored');
            $this->life->advanceSafety($owner);
            $db->audit($owner, 'service_restored');
        });
    }
}
