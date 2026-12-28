<?php
declare(strict_types=1);

namespace YoursRemotely\Support;

final class Secrets
{
    public static function id(): string
    {
        return bin2hex(random_bytes(16));
    }

    public static function token(string $kind): string
    {
        return $kind.'_'.rtrim(strtr(base64_encode(random_bytes(32)), '+/', '-_'), '=');
    }

    public static function digest(#[\SensitiveParameter] string $value): string
    {
        return hash('sha256', $value);
    }

    public static function password(#[\SensitiveParameter] string $value): string
    {
        return password_hash($value, PASSWORD_ARGON2ID, ['memory_cost' => 65536, 'time_cost' => 3, 'threads' => 1]);
    }
}
