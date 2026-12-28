<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Support\{Config, Secrets};
use PHPUnit\Framework\TestCase;

final class ConfigTest extends TestCase
{
    private array $original = [];
    private string $path;

    protected function setUp(): void
    {
        $this->path = sys_get_temp_dir().'/yr-config-'.Secrets::id();
        mkdir($this->path, 0700);
        foreach ([
            'APP_ENV' => 'prod', 'APP_ORIGIN' => trim(file_get_contents(dirname(__DIR__, 2).'/contracts/service-origin.txt')),
            'MYSQL_USER' => 'app', 'MYSQL_DATABASE' => 'example',
            'MYSQL_PASSWORD' => 'not-used', 'REDIS_URL' => 'not-used', 'CREDENTIALS_DIRECTORY' => $this->path,
        ] as $key => $value) {
            $this->original[$key] = getenv($key);
            putenv($key.'='.$value);
        }
    }

    protected function tearDown(): void
    {
        foreach ($this->original as $key => $value) putenv($value === false ? $key : $key.'='.$value);
        foreach (glob($this->path.'/*') as $file) unlink($file);
        rmdir($this->path);
    }

    public function testCredentialsAreReadWithoutExposingThemInServiceEnvironment(): void
    {
        $password = Secrets::id();
        file_put_contents($this->path.'/mysql-password', $password."\n");
        file_put_contents($this->path.'/redis-url', "redis://127.0.0.1:6379/0\r\n");
        $config = Config::load();
        self::assertTrue($config->production);
        self::assertTrue(hash_equals($password, $config->password));
        self::assertSame('redis://127.0.0.1:6379/0', $config->redisUrl);
        foreach (["", "x\nsecond", str_repeat('x', 4097), "\0"] as $invalid) {
            file_put_contents($this->path.'/mysql-password', $invalid);
            $this->checkRefusal('Invalid service credential mysql-password');
        }
        unlink($this->path.'/mysql-password');
        $this->checkRefusal('Invalid service credential mysql-password');
    }

    public function testProductionUsesTheChosenApexAndDevelopmentDefaultsToLoopback(): void
    {
        putenv('CREDENTIALS_DIRECTORY');
        putenv('APP_ORIGIN');
        self::assertSame('https://yoursremotely.app', Config::load()->origin);
        putenv('APP_ORIGIN=https://app.yoursremotely.app');
        $this->checkRefusal('Service origin does not match the application build');
        putenv('APP_ORIGIN');
        foreach (['dev','test'] as $mode) {
            putenv('APP_ENV='.$mode);
            self::assertSame('http://127.0.0.1:5173', Config::load()->origin);
        }
    }

    public function testProductionCannotUseAnInsecureOrigin(): void
    {
        putenv('CREDENTIALS_DIRECTORY');
        foreach (['http://127.0.0.1:5173', 'http://remote.example', 'https://example/path', 'https://user@example.com'] as $origin) {
            putenv('APP_ORIGIN='.$origin);
            $this->checkRefusal('APP_ORIGIN must be an HTTPS origin or a local development origin');
        }
        putenv('APP_ORIGIN=https://elsewhere.invalid');
        $this->checkRefusal('Service origin does not match the application build');
        putenv('APP_ORIGIN');
        self::assertSame(trim(file_get_contents(dirname(__DIR__, 2).'/contracts/service-origin.txt')), Config::load()->origin);
        putenv('APP_ENV=dev');
        putenv('APP_ORIGIN=http://127.0.0.1:5173');
        self::assertFalse(Config::load()->production);
    }

    public function testRestoreNeedsASeparateOfflineConfigurationAndDoesNotReadCacheCredentials(): void
    {
        file_put_contents($this->path.'/mysql-password', Secrets::id());
        foreach (['prod', 'dev', 'test', 'restore'] as $mode) {
            putenv('APP_ENV='.$mode);
            try {
                Config::load(offlineRestore: true);
                self::fail('Restore accepted a normal environment or database');
            } catch (\RuntimeException $error) {
                self::assertSame($mode === 'restore' ? 'Invalid database name' :
                    'Restore mode is reserved for offline recovery', $error->getMessage());
            }
        }
        putenv('MYSQL_DATABASE=sample_restore');
        $this->checkRefusal('Restore mode is reserved for offline recovery');
        self::assertSame('', Config::load(offlineRestore: true)->redisUrl);
    }

    private function checkRefusal(string $reason): void
    {
        try {
            Config::load();
            self::fail('Unsafe configuration accepted');
        } catch (\RuntimeException $error) {
            self::assertSame($reason, $error->getMessage());
        }
    }
}
