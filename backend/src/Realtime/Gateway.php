<?php
declare(strict_types=1);

namespace YoursRemotely\Realtime;

use YoursRemotely\Services;
use YoursRemotely\Support\{Config, Fault, Input, Json, Secrets};
use Workerman\Connection\TcpConnection;
use Workerman\Protocols\Http\Request;
use Workerman\Timer;
use Workerman\Worker;

final class Gateway
{
    private ?Services $services = null;
    private float $retryNoticesAt = 0;

    public function __construct(private readonly Config $config) {}

    private function app(): Services
    {
        return $this->services ??= new Services($this->config);
    }

    public function attach(Worker $worker): void
    {
        $worker->onConnect = function (TcpConnection $connection) use ($worker) {
            $pending = 0;
            foreach ($worker->connections as $other) {
                if (!isset($other->context->peer->actor)) ++$pending;
            }
            if (count($worker->connections) > 250 || $pending > 24) {
                $connection->destroy();
                return;
            }
            $connection->protocol = SocketProtocol::class;
            $connection->maxPackageSize = 4096;
            $connection->maxSendBufferSize = 131072;
            $connection->context->peer = new Peer();
            $connection->onBufferFull = static fn (TcpConnection $socket) => $socket->destroy();
        };
        $worker->onWebSocketConnect = function (TcpConnection $connection, Request $request) {
            $origin = $request->header('origin');
            if ($request->method() !== 'GET' || $request->uri() !== '/ws' ||
                strtolower((string) $request->header('upgrade')) !== 'websocket' ||
                !in_array('upgrade', array_map('trim', explode(',', strtolower((string) $request->header('connection')))), true) ||
                ($origin !== null && $origin !== $this->config->origin)) {
                $connection->close("HTTP/1.1 403 Forbidden\r\nConnection: close\r\nContent-Length: 0\r\n\r\n", true);
            }
        };
        $worker->onMessage = function (TcpConnection $connection, string $raw) use ($worker) {
            $this->protect($connection, function () use ($connection, $raw, $worker) {
                $peer = $connection->context->peer;
                Fault::require(!$peer->expired(Peer::now()), 'ack_timeout', 409);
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
                    $peer->ownerKey = Secrets::digest($actor->owner);
                    $this->sendState($connection, $peer);
                    return;
                }
                $body->only('type', 'v', 'seq')->enum('type', ['ack']);
                $peer->acknowledge($body->integer('seq', 1, PHP_INT_MAX), Peer::now());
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
            // The low-level decoder can print malformed wire buffers. Keep lifecycle logs in the
            // parent, and use only sanitized error_log entries in this network-facing child.
            Worker::$outputStream = fopen('/dev/null', 'ab');
            Worker::$logFile = '/dev/null';
            // This deployment has one gateway. No previously connected device survives a worker restart.
            $this->app()->life->retireConnections();
            Timer::add(0.2, function () use ($worker) {
                if (!$worker->connections) return;
                $changes = $this->notices();
                foreach ($worker->connections as $connection) {
                    $peer = $connection->context->peer;
                    $now = Peer::now();
                    if ($peer->expired($now)) {
                        SocketProtocol::finish($connection);
                    } elseif ($peer->actor && ($peer->nextCheck <= $now || isset($changes[$peer->ownerKey]))) {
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

    /** @return array<string,true> */
    private function notices(): array
    {
        if ($this->retryNoticesAt > Peer::now()) return [];
        try {
            return $this->app()->wakeups->take();
        } catch (\Throwable) {
            $this->retryNoticesAt = Peer::now() + 10;
            error_log('Live change notifications unavailable. Using periodic refresh.');
            return [];
        }
    }

    private function sendState(TcpConnection $connection, Peer $peer): void
    {
        $data = $this->app()->state->snapshot($peer->actor, $peer->generation);
        // Idle clients still get authoritative heartbeats if notices are delayed or lost.
        // Active requests receive faster independent checks.
        $now = Peer::now();
        $checkOften = false;
        foreach ($data['requests'] ?? [] as $delivery) {
            if (in_array($delivery['status'], ['requested', 'accepted', 'executing'], true)) $checkOften = true;
        }
        $peer->nextCheck = $now + ($checkOften ? 0.39 : 1.8);
        $signature = Secrets::digest(Json::encode($data));
        if ($signature === $peer->lastState && $now - $peer->sentAt < 1.8) {
            $peer->nextCheck = min($peer->nextCheck, $peer->sentAt + 1.8);
            return;
        }
        $peer->lastState = $signature;
        $connection->send(Json::encode([
            'v' => 1, 'type' => 'state', 'seq' => $peer->sent(Peer::now()), 'serverTime' => time(), 'data' => $data,
        ]));
    }

    private function protect(TcpConnection $connection, callable $work): void
    {
        try {
            $work();
        } catch (Fault $e) {
            $connection->send(Json::encode(['v' => 1, 'type' => 'error', 'error' => $e->error]));
            SocketProtocol::finish($connection);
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
