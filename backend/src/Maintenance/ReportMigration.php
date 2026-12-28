<?php
declare(strict_types=1);

namespace YoursRemotely\Maintenance;

use YoursRemotely\Support\Database;

/** MySQL commits the first ALTER atomically, before backfill or the migration checksum. */
final class ReportMigration
{
    public static function alreadyAltered(Database $db, string $statement): bool
    {
        if (!str_starts_with(trim($statement), 'ALTER TABLE interaction_reports DROP FOREIGN KEY interaction_reports_ibfk_1,')) {
            return false;
        }
        $keys = $db->all("SELECT k.column_name AS col, k.referenced_table_name AS parent, r.delete_rule AS rule_name
            FROM information_schema.key_column_usage k JOIN information_schema.referential_constraints r
              ON k.constraint_schema = r.constraint_schema AND k.constraint_name = r.constraint_name
            WHERE k.table_schema = DATABASE() AND k.table_name = 'interaction_reports'
              AND k.referenced_column_name = 'id' ORDER BY k.column_name");
        return $keys === [
            ['col'=>'reporter_id', 'parent'=>'users', 'rule_name'=>'CASCADE'],
            ['col'=>'sender_id', 'parent'=>'users', 'rule_name'=>'CASCADE'],
        ] && ExistingIndex::matches($db, 'CREATE INDEX pending_reports ON interaction_reports (handled_at, reported_at, interaction_id)')
            && $db->value("SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = DATABASE()
                AND table_name = 'interaction_reports' AND column_name IN ('reporter_id','sender_id','link_id')
                AND column_type = 'char(32)'") === 3;
    }
}
