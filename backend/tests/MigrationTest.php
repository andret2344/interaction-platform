<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Maintenance\{ExistingIndex, ReportMigration};

final class MigrationTest extends ApiCase
{
    public function testReportQueueRetrySkipsOnlyTheCommittedStructuralChange(): void
    {
        $migration = file_get_contents(dirname(__DIR__).'/migrations/018_report_queue.sql');
        $statements = preg_split('/;\s*(?:\r?\n|$)/', $migration, -1, PREG_SPLIT_NO_EMPTY);
        self::assertCount(3, $statements);
        foreach ($statements as $index => $sql) {
            self::assertSame($index === 0, ReportMigration::alreadyAltered($this->s->db, $sql));
        }
    }

    public function testRetryRecognizesOnlyExactIndexDefinitions(): void
    {
        $db = $this->s->db;
        $migration = file_get_contents(dirname(__DIR__).'/migrations/007_link_expiry_indexes.sql');
        $indexes = preg_split('/;\s*(?:\r?\n|$)/', $migration, -1, PREG_SPLIT_NO_EMPTY);
        self::assertCount(3, $indexes);
        foreach ($indexes as $statement) {
            self::assertTrue(ExistingIndex::matches($db, $statement));
        }
        self::assertFalse(ExistingIndex::matches($db, 'CREATE INDEX owner_link_expiry ON open_links (owner_id, expires_at, revoked_at)'));
        self::assertFalse(ExistingIndex::matches($db, 'CREATE INDEX owner_link_expiry ON open_links (owner_id, revoked_at)'));
        self::assertFalse(ExistingIndex::matches($db, 'CREATE INDEX owner_link_expiry ON guests (owner_id, revoked_at, expires_at)'));
        self::assertFalse(ExistingIndex::matches($db, 'CREATE INDEX digest ON guests (digest)'));
        self::assertTrue(ExistingIndex::matches($db, 'CREATE INDEX audit_page ON audit (owner_id, occurred_at DESC, id)'));
        self::assertFalse(ExistingIndex::matches($db, 'CREATE INDEX audit_page ON audit (owner_id, occurred_at, id)'));
        self::assertFalse(ExistingIndex::matches($db, 'CREATE INDEX audit_page ON audit (owner_id, occurred_at DESC, id DESC)'));
        self::assertFalse(ExistingIndex::matches($db, 'CREATE UNIQUE INDEX owner_link_expiry ON open_links (owner_id, revoked_at, expires_at)'));
        self::assertFalse(ExistingIndex::matches($db, 'SELECT 1'));
    }
}
