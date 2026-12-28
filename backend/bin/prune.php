<?php
declare(strict_types=1);

use YoursRemotely\Maintenance\Retention;
use YoursRemotely\Support\{Config, Database, Json};

require dirname(__DIR__).'/vendor/autoload.php';

ini_set('zend.exception_ignore_args', '1');
if (!in_array(array_slice($argv, 1), [[], ['--apply'], ['--dry-run']], true)) {
    fwrite(STDERR, "Usage: php bin/prune.php [--dry-run|--apply]\n");
    exit(2);
}
$apply = ($argv[1] ?? '') === '--apply';
try {
    $db = new Database(Config::load(offlineRestore: getenv('APP_ENV') === 'restore'));
    if (!$db->value("SELECT GET_LOCK(CONCAT('yr-prune-', DATABASE()), 0)")) {
        throw new RuntimeException('Cleanup already running');
    }
    try {
        $rows = (new Retention($db))->run($apply);
        echo Json::encode(['applied' => $apply, 'rows' => $rows])."\n";
    } finally {
        $db->value("SELECT RELEASE_LOCK(CONCAT('yr-prune-', DATABASE()))");
    }
} catch (Throwable $e) {
    fwrite(STDERR, 'Retention failed ('.get_class($e)."). Check database availability and permissions.\n");
    exit(1);
}
