<?php
declare(strict_types=1);

namespace Interaction\Support;

final readonly class Config
{
    public function __construct(
        public string $origin,
        public string $dsn,
        public string $user,
        #[\SensitiveParameter] public string $password,
        #[\SensitiveParameter] public string $redisUrl,
        public string $socketListen,
        public bool $production,
    ) {}

    public static function load(): self
    {
        $env = static function (string $key, ?string $default = null): string {
            $value = getenv($key);
            if ($value !== false && $value !== '') {
                return $value;
            }
            return $default ?? throw new \RuntimeException("Missing environment variable $key");
        };
        $origin = $env('APP_ORIGIN');
        $production = $env('APP_ENV', 'prod') !== 'dev' && $env('APP_ENV', 'prod') !== 'test';
        $secure = preg_match('~^https://[a-zA-Z0-9.-]+(:[0-9]{1,5})?$~D', $origin);
        $local = preg_match('~^http://(localhost|127\.0\.0\.1)(:[0-9]{1,5})?$~D', $origin);
        if (!$secure && ($production || !$local)) {
            throw new \RuntimeException('APP_ORIGIN must be an HTTPS origin or a local development origin');
        }
        $host = $env('MYSQL_HOST', '127.0.0.1');
        $port = $env('MYSQL_PORT', '3306');
        $name = $env('MYSQL_DATABASE');
        if (!preg_match('/^[a-zA-Z0-9_]+$/D', $name)) {
            throw new \RuntimeException('Invalid database name');
        }
        return new self(
            $origin, "mysql:host=$host;port=$port;dbname=$name;charset=utf8mb4",
            $env('MYSQL_USER'), $env('MYSQL_PASSWORD'), $env('REDIS_URL'),
            $env('SOCKET_LISTEN', '127.0.0.1:8790'), $production
        );
    }
}
