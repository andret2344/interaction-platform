<?php
declare(strict_types=1);

namespace YoursRemotely\Support;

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

    public static function load(bool $offlineRestore = false): self
    {
        $env = static function (string $key, ?string $default = null): string {
            $value = getenv($key);
            if ($value !== false && $value !== '') {
                return $value;
            }
            return $default ?? throw new \RuntimeException("Missing environment variable $key");
        };
        // A systemd unit may mount per-service credentials. Never silently fall
        // back to process secrets if a configured mount is missing or malformed.
        $directory = getenv('CREDENTIALS_DIRECTORY');
        $credential = static function (string $file, string $key) use ($directory, $env): string {
            if ($directory === false || $directory === '') return $env($key);
            $secret = str_starts_with($directory, '/') ? @file_get_contents($directory.'/'.$file, length: 4097) : false;
            $value = $secret === false ? '' : rtrim($secret, "\r\n");
            if ($value === '' || strlen((string) $secret) > 4096 || strpbrk($value, "\r\n\0") !== false) {
                throw new \RuntimeException("Invalid service credential $file");
            }
            return $value;
        };
        $environment = $env('APP_ENV', 'prod');
        if (($environment === 'restore') !== $offlineRestore || ($offlineRestore && PHP_SAPI !== 'cli')) {
            throw new \RuntimeException('Restore mode is reserved for offline recovery');
        }
        $official = trim((string) file_get_contents(dirname(__DIR__, 3).'/contracts/service-origin.txt'));
        $production = !in_array($environment, ['dev', 'test'], true);
        $origin = $env('APP_ORIGIN', $production ? $official : 'http://127.0.0.1:5173');
        $secure = preg_match('~^https://[a-zA-Z0-9.-]+(:[0-9]{1,5})?$~D', $origin);
        $local = preg_match('~^http://(localhost|127\.0\.0\.1)(:[0-9]{1,5})?$~D', $origin);
        if (!$secure && ($production || !$local)) {
            throw new \RuntimeException('APP_ORIGIN must be an HTTPS origin or a local development origin');
        }
        if ($production && !$offlineRestore && $origin !== $official) {
            throw new \RuntimeException('Service origin does not match the application build');
        }
        $host = $env('MYSQL_HOST', '127.0.0.1');
        $port = $env('MYSQL_PORT', '3306');
        $name = $env('MYSQL_DATABASE');
        if (!preg_match('/^[a-zA-Z0-9_]+$/D', $name) || ($offlineRestore && !str_ends_with($name, '_restore'))) {
            throw new \RuntimeException('Invalid database name');
        }
        return new self(
            $origin, "mysql:host=$host;port=$port;dbname=$name;charset=utf8mb4",
            $env('MYSQL_USER'), $credential('mysql-password', 'MYSQL_PASSWORD'), $offlineRestore ? '' : $credential('redis-url', 'REDIS_URL'),
            $env('SOCKET_LISTEN', '127.0.0.1:8790'), $production
        );
    }
}
