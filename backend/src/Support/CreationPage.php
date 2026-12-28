<?php
declare(strict_types=1);

namespace YoursRemotely\Support;

/** Keyset pages over an immutable creation time and a private, random row ID. */
final class CreationPage
{
    public const SIZE = 25;

    /** Use only inside a single table query with a separate owner or link predicate. */
    public static function boundary(Input $query): array
    {
        if (!isset($query->data['before'])) return ['', []];
        [$time, $id] = explode('.', $query->pattern('before', '/^[1-9][0-9]{0,11}[.][a-f0-9]{32}$/D'));
        return [' AND (created_at < ? OR (created_at = ? AND id < ?))', [(int) $time, (int) $time, $id]];
    }

    /** Remove the look-ahead row. Pinned sessions never count towards the history page. */
    public static function finish(array &$rows, int $pinned = 0): ?string
    {
        if (count($rows) <= $pinned + self::SIZE) return null;
        array_pop($rows);
        $last = $rows[array_key_last($rows)];
        return $last['created_at'].'.'.$last['id'];
    }
}
