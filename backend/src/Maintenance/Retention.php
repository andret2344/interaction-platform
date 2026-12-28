<?php
declare(strict_types=1);

namespace YoursRemotely\Maintenance;

use YoursRemotely\Delivery\Lifecycle;
use YoursRemotely\Support\Database;

/** Bounded, restartable cleanup. SQL names and predicates are internal constants. */
final readonly class Retention
{
    private const BATCH = 500;
    public const HISTORY_DAYS = 30;
    public const AUDIT_DAYS = 90;
    public const REPORT_DAYS = 90;
    public const HANDLED_REPORT_DAYS = 30;

    public function __construct(private Database $db) {}

    /** @return array<string,int> Aggregate counts only. No subject identifiers or payloads. */
    public function run(bool $apply = false): array
    {
        $now = time();
        $history = $now - self::HISTORY_DAYS * 86400;
        $rules = [
            'sessions' => ['expires_at <= ?', $now],
            'account_codes' => ['expires_at <= ?', $now],
            'permissions' => ['expires_at <= ?', $now],
            'group_grants' => ['expires_at <= ?', $now],
            // An exhausted social link no longer admits anyone, even when it has no scheduled expiry.
            'invitation_links' => ['IF(uses_count >= max_uses, created_at, COALESCE(revoked_at, expires_at)) <= ?', $history],
            'connections' => ['accepted_at IS NULL AND created_at <= ?', $history],
            'interactions' => ['NOT ('.Lifecycle::ACTIVE.') AND updated_at <= ?', $history],
            'interaction_reports' => ['reported_at <= ? OR (handled_at IS NOT NULL AND reported_at <= ?)',
                $now - self::REPORT_DAYS * 86400, $now - self::HANDLED_REPORT_DAYS * 86400],
            'flow_runs' => ["status <> 'running' AND updated_at <= ?", $history],
            'guests' => ['LEAST(COALESCE(revoked_at, expires_at), expires_at) <= ?', $history],
            'open_links' => ['COALESCE(revoked_at, used_at, expires_at) <= ?', $history],
            // Deleting an expired enrollment would cascade to still-valid URLs.
            'devices' => ['expires_at <= ? AND NOT EXISTS (SELECT 1 FROM open_links l WHERE l.device_id = devices.id
                AND (COALESCE(l.revoked_at, l.used_at, l.expires_at) <= ?) IS NOT TRUE)', $history, $history],
            'audit' => ['occurred_at <= ?', $now - self::AUDIT_DAYS * 86400],
        ];
        $counts = [];
        foreach ($rules as $table => $rule) {
            $filter = array_shift($rule);
            if (!$apply) {
                $counts[$table] = (int) $this->db->value("SELECT COUNT(*) FROM $table WHERE $filter", $rule);
                continue;
            }
            $counts[$table] = 0;
            do {
                $deleted = $this->db->execute("DELETE FROM $table WHERE $filter LIMIT ".self::BATCH, $rule);
                $counts[$table] += $deleted;
            } while ($deleted === self::BATCH);
        }
        // Digests are unusable after expiry. Erase the PIN hash separately from visit history.
        $where = 'pin_hash IS NOT NULL AND (revoked_at IS NOT NULL OR used_at IS NOT NULL OR expires_at <= ?)';
        if ($apply) {
            $counts['pin_hashes'] = 0;
            do {
                $removed = $this->db->execute("UPDATE open_links SET pin_hash = NULL WHERE $where LIMIT ".self::BATCH, [$now]);
                $counts['pin_hashes'] += $removed;
            } while ($removed === self::BATCH);
        } else {
            $counts['pin_hashes'] = (int) $this->db->value("SELECT COUNT(*) FROM open_links WHERE $where", [$now]);
        }
        return $counts;
    }
}
