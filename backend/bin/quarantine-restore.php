<?php
declare(strict_types=1);

use YoursRemotely\Maintenance\RestoreQuarantine;
use YoursRemotely\Support\{Config, Database, Json};

require dirname(__DIR__).'/vendor/autoload.php';

ini_set('zend.exception_ignore_args', '1');
$name = getenv('MYSQL_DATABASE');
$apply = $argc === 2 && $argv[1] === '--apply-to='.$name;
if (getenv('APP_ENV') !== 'restore' || !$name || !preg_match('/^[a-zA-Z0-9_]+_restore$/D', $name)
    || (!$apply && !in_array(array_slice($argv, 1), [[], ['--dry-run']], true))) {
    fwrite(STDERR, "Requires APP_ENV=restore and an offline database ending in _restore.\n".
        "Usage: php bin/quarantine-restore.php [--dry-run|--apply-to=NAME_restore]\n");
    exit(2);
}
try {
    $db = new Database(Config::load(offlineRestore: true));
    if ($db->value('SELECT DATABASE()') !== $name || !$db->value("SELECT GET_LOCK('yr-quarantine-restore', 0)")) {
        throw new RuntimeException('Unexpected database or concurrent restore');
    }
    try {
        $recovery = new RestoreQuarantine($db);
        $pending = $recovery->pending();
        $remaining = $apply ? $recovery->apply() : $pending;
        echo Json::encode(['applied' => $apply, 'before' => $pending, 'remaining' => $remaining])."\n";
    } finally {
        $db->value("SELECT RELEASE_LOCK('yr-quarantine-restore')");
    }
} catch (Throwable $e) {
    fwrite(STDERR, 'Recovery failed ('.get_class($e)."). Keep the restored database offline.\n");
    exit(1);
}
