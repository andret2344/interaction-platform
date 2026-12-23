<?php
declare(strict_types=1);

use Interaction\Http\Api;
use Interaction\Services;
use Interaction\Support\Config;
use Symfony\Component\HttpFoundation\Request;

require dirname(__DIR__).'/vendor/autoload.php';

ini_set('display_errors', '0');
ini_set('zend.exception_ignore_args', '1');
try {
    $api = new Api(new Services(Config::load()));
    $response = $api->handle(Request::createFromGlobals());
} catch (Throwable $e) {
    $response = Api::unexpected($e);
}
$response->send();
