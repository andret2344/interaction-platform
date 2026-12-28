<?php
declare(strict_types=1);

use YoursRemotely\Maintenance\Retention;
use YoursRemotely\Support\{Config, Database, Json};

if (PHP_SAPI !== 'cli') {
    http_response_code(404);
    exit;
}
require dirname(__DIR__).'/vendor/autoload.php';

ini_set('zend.exception_ignore_args', '1');
ini_set('display_errors', '0');
$action = $argv[1] ?? '';
$argument = $argv[2] ?? '';
$list = $action === 'list' && ($argc === 2 || ($argc === 3 && preg_match('/^[1-9][0-9]{0,11}[.][a-f0-9]{32}$/D', $argument)));
$handle = $action === 'handle' && $argc === 3 && preg_match('/^[a-f0-9]{32}$/D', $argument);
if (!$list && !$handle) {
    fwrite(STDERR, "Usage: php bin/reports.php list [cursor] | handle <interaction-id>\n");
    exit(2);
}

try {
    $db = new Database(Config::load());
    $now = time();
    $oldest = $now - Retention::REPORT_DAYS * 86400;
    if ($handle) {
        $changed = $db->execute('UPDATE interaction_reports SET handled_at = ?
            WHERE interaction_id = ? AND handled_at IS NULL AND reported_at > ?', [$now, $argument, $oldest]);
        if (!$changed && !$db->value('SELECT 1 FROM interaction_reports WHERE interaction_id = ? AND handled_at IS NOT NULL
            AND reported_at > ?', [$argument, $now - Retention::HANDLED_REPORT_DAYS * 86400])) {
            fwrite(STDERR, "Report not found or expired.\n");
            exit(3);
        }
        echo Json::encode(['handled'=>true, 'changed'=>(bool) $changed])."\n";
        exit;
    }

    $where = 'handled_at IS NULL AND reported_at > ?';
    $args = [$oldest];
    if ($argument !== '') {
        [$time, $id] = explode('.', $argument);
        $where .= ' AND (reported_at > ? OR (reported_at = ? AND interaction_id > ?))';
        array_push($args, (int) $time, (int) $time, $id);
    }
    // This output is private operator data. Never join to interactions or user profiles.
    $rows = $db->all("SELECT interaction_id AS interactionId, category, reported_at AS reportedAt,
        reporter_id AS reporterId, sender_id AS senderId, link_id AS linkId
        FROM interaction_reports WHERE $where ORDER BY reported_at, interaction_id LIMIT 51", $args);
    $next = null;
    if (count($rows) > 50) {
        array_pop($rows);
        $last = $rows[array_key_last($rows)];
        $next = $last['reportedAt'].'.'.$last['interactionId'];
    }
    echo Json::encode(['reports'=>$rows, 'next'=>$next])."\n";
} catch (Throwable) {
    fwrite(STDERR, "Report command failed. Check database availability, permissions and migrations.\n");
    exit(1);
}
