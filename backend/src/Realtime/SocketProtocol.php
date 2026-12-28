<?php
declare(strict_types=1);

namespace YoursRemotely\Realtime;

use Workerman\Connection\TcpConnection;
use Workerman\Protocols\Websocket;

/** All v1 messages are UTF-8 JSON text. Workerman handles masking, control frames and assembly. */
final class SocketProtocol extends Websocket
{
    /** RFC 6455 close frame with a numeric status only. No raw client input is reflected. */
    public static function finish(TcpConnection $connection, int $code = 1008): void
    {
        if (empty($connection->context->websocketHandshake)) {
            $connection->destroy();
            return;
        }
        $connection->close("\x88\x02".pack('n', $code), true);
    }

    public static function input(string $buffer, TcpConnection $connection): int
    {
        if ($buffer !== '' && !empty($connection->context->websocketHandshake) && (ord($buffer[0]) & 15) === 2) {
            self::finish($connection, 1003);
            return 0;
        }
        return parent::input($buffer, $connection);
    }
}
