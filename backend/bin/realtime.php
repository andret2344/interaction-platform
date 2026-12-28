<?php
declare(strict_types=1);

use YoursRemotely\Realtime\Gateway;
use YoursRemotely\Support\Config;
use Workerman\Worker;

require dirname(__DIR__).'/vendor/autoload.php';

ini_set('zend.exception_ignore_args', '1');
ini_set('display_errors', '0');
// systemd supplies a private, writable /run directory on read-only deployments.
$var = getenv('RUNTIME_DIRECTORY') ?: dirname(__DIR__).'/var';
if (!is_dir($var)) {
    mkdir($var, 0700, true);
}
Worker::$pidFile = $var.'/realtime.pid';
Worker::$logFile = $var.'/realtime.log';
Worker::$statusFile = $var.'/realtime.status';
$config = Config::load();
$worker = new Worker('websocket://'.$config->socketListen);
$worker->name = 'yours-remotely-realtime';
$worker->count = 1;
(new Gateway($config))->attach($worker);
Worker::runAll();
