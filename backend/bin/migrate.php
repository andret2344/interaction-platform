<?php
declare(strict_types=1);

use YoursRemotely\Maintenance\{ExistingIndex, ReportMigration};
use YoursRemotely\Support\Config;
use YoursRemotely\Support\Database;

require dirname(__DIR__).'/vendor/autoload.php';

$db = new Database(Config::load(offlineRestore: getenv('APP_ENV') === 'restore'));
if (!$db->value("SELECT GET_LOCK(CONCAT('yr-migrate-', DATABASE()), 15)")) {
    throw new RuntimeException('Another migration is running');
}
try {
    $db->execute('CREATE TABLE IF NOT EXISTS migrations (name VARCHAR(128) PRIMARY KEY, checksum CHAR(64) NOT NULL, applied_at BIGINT NOT NULL)');
    $files = glob(dirname(__DIR__).'/migrations/*.sql');
    sort($files, SORT_STRING);
    foreach ($files as $file) {
        $name = basename($file);
        $sql = file_get_contents($file);
        $checksum = hash('sha256', str_replace("\r\n", "\n", $sql));
        $exists = $db->value('SELECT checksum FROM migrations WHERE name = ?', [$name]);
        if ($exists) {
            if ($exists !== $checksum) {
                throw new RuntimeException("Applied migration changed: $name");
            }
            continue;
        }
        // DDL implicitly commits in MySQL. Keep each migration restartable.
        foreach (preg_split('/;\s*(?:\r?\n|$)/', $sql, -1, PREG_SPLIT_NO_EMPTY) as $statement) {
            if (trim($statement) === 'ALTER TABLE users DROP COLUMN rewards_enabled'
                && !$db->value("SELECT 1 FROM information_schema.columns WHERE table_schema = DATABASE()
                    AND table_name = 'users' AND column_name = 'rewards_enabled'")) {
                continue;
            }
            if (!ExistingIndex::matches($db, $statement) && !ReportMigration::alreadyAltered($db, $statement)) {
                $db->execute($statement);
            }
        }
        $db->execute('INSERT INTO migrations VALUES (?, ?, ?)', [$name, $checksum, time()]);
        echo "Applied $name\n";
    }
    echo "Schema current\n";
} finally {
    $db->value("SELECT RELEASE_LOCK(CONCAT('yr-migrate-', DATABASE()))");
}
