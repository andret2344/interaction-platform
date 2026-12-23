<?php
declare(strict_types=1);

namespace Interaction\Realtime;

use Interaction\Services;
use Interaction\Support\{Config, Fault, Input, Json, Secrets};
use Workerman\Connection\TcpConnection;
use Workerman\Protocols\Http\Request;
use Workerman\Timer;
use Workerman\Worker;

final class Gateway
{
    private ?Services $services = null;

    public function __construct(private readonly Config $config) {}

    private function app(): Services
    {
        return $this->services ??= new Services($this->config);
    }

    public function attach(Worker $worker): void
    {
        $worker->onConnect = function (TcpConnection $connection) use ($worker) {
            if (count($worker->connections) > 250) {
                $connection->destroy();
                return;
            }
            $connection->maxPackageSize = 4096;
            $connection->maxSendBufferSize = 131072;
            $connection->context->peer = new Peer();
            $connection->onBufferFull = static fn (TcpConnection $socket) => $socket->destroy();
        };
        $worker->onWebSocketConnect = function (TcpConnection $connection, Request $request) {
            $origin = $request->header('origin');
            if ($request->uri() !== '/ws' || ($origin !== null && $origin !== $this->config->origin)) {
                $connection->close("HTTP/1.1 403 Forbidden\r\nConnection: close\r\nContent-Length: 0\r\n\r\n", true);
            }
        };
        $worker->onMessage = function (TcpConnection $connection, string $raw) use ($worker) {
            $this->protect($connection, function () use ($connection, $raw, $worker) {
                $peer = $connection->context->peer;
                if ($peer->window !== time()) {
                    $peer->window = time();
                    $peer->frames = 0;
                }
                Fault::require(++$peer->frames <= 8 && strlen($raw) <= 1024, 'rate_limited', 429);
                $body = new Input(Json::object($raw));
                $body->integer('v', 1, 1);
                if (!$peer->actor) {
                    $body->only('type', 'v', 'ticket')->enum('type', ['auth']);
                    $actor = $this->app()->auth->redeem($body->string('ticket', 45, 45, false));
                    $others = 0;
                    foreach ($worker->connections as $other) {
                        if (($other->context->peer->actor->id ?? null) === $actor->id) {
                            ++$others;
                        }
                    }
                    Fault::require($others < 5, 'socket_limit', 429);
                    $peer->generation = $this->app()->state->connect($actor);
                    $peer->actor = $actor;
                    $this->sendState($connection, $peer);
                    return;
                }
                $body->only('type', 'v', 'seq')->enum('type', ['ack']);
                $peer->lastAck = $body->integer('seq', $peer->lastAck + 1, $peer->seq);
                $peer->lastSeen = microtime(true);
                $this->app()->state->acknowledge($peer->actor, $peer->generation);
            });
        };
        $worker->onClose = function (TcpConnection $connection) {
            $peer = $connection->context->peer ?? null;
            if ($peer?->actor?->kind === 'device') {
                try {
                    $this->app()->life->disconnect($peer->actor->id, $peer->generation);
                } catch (\Throwable $e) {
                    $this->failed($e);
                }
            }
        };
        $worker->onWorkerStart = function (Worker $worker) {
            // This deployment has one gateway. No previously connected device survives a worker restart.
            $this->app()->life->retireConnections();
            Timer::add(0.5, function () use ($worker) {
                foreach ($worker->connections as $connection) {
                    $peer = $connection->context->peer;
                    if (microtime(true) - $peer->lastSeen > 5.5) {
                        $connection->destroy();
                    } elseif ($peer->actor) {
                        $this->protect($connection, fn () => $this->sendState($connection, $peer));
                    }
                }
            });
            Timer::add(1, function () {
                try {
                    $this->app()->life->sweep();
                    $this->app()->runner->tick();
                } catch (\Throwable $e) {
                    $this->failed($e);
                }
            });
        };
    }

    private function sendState(TcpConnection $connection, Peer $peer): void
    {
        $data = $this->app()->state->snapshot($peer->actor, $peer->generation);
        $signature = Secrets::digest(Json::encode($data));
        if ($signature === $peer->lastState && microtime(true) - $peer->sentAt < 1.8) {
            return;
        }
        $peer->lastState = $signature;
        $peer->sentAt = microtime(true);
        $connection->send(Json::encode([
            'v' => 1, 'type' => 'state', 'seq' => ++$peer->seq, 'serverTime' => time(), 'data' => $data,
        ]));
    }

    private function protect(TcpConnection $connection, callable $work): void
    {
        try {
            $work();
        } catch (Fault $e) {
            $connection->close(Json::encode(['v' => 1, 'type' => 'error', 'error' => $e->error]));
        } catch (\Throwable $e) {
            $this->failed($e);
            $connection->destroy();
        }
    }

    private function failed(\Throwable $error): void
    {
        error_log('Realtime failure '.get_class($error).' in '.basename($error->getFile()).' line '.$error->getLine());
        $this->services = null;
    }
}
