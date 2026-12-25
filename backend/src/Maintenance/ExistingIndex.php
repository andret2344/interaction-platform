<?php
declare(strict_types=1);

namespace Interaction\Maintenance;

use Interaction\Support\Database;

/** MySQL may commit CREATE INDEX before the migration checksum can be recorded. */
final class ExistingIndex
{
    /** Recognize only simple, visible and non-unique BTREEs over full ascending columns. */
    public static function matches(Database $db, string $statement): bool
    {
        $pattern = '/^CREATE INDEX (\w+) ON (\w+) \((\w+(?:,\s*\w+)*)\)$/D';
        if (!preg_match($pattern, trim($statement), $match)) return false;

        $parts = $db->all(
            'SELECT COLUMN_NAME, NON_UNIQUE, INDEX_TYPE, IS_VISIBLE, SUB_PART, COLLATION
             FROM information_schema.statistics
             WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = ? AND INDEX_NAME = ? ORDER BY SEQ_IN_INDEX',
            [$match[2], $match[1]]
        );
        foreach ($parts as $part) {
            if (!$part['NON_UNIQUE'] || $part['INDEX_TYPE'] !== 'BTREE' || $part['IS_VISIBLE'] !== 'YES' ||
                $part['SUB_PART'] !== null || $part['COLLATION'] !== 'A') return false;
        }
        // An existing name alone is insufficient. Let MySQL reject a conflicting definition.
        return array_column($parts, 'COLUMN_NAME') === preg_split('/,\s*/', $match[3]);
    }
}
