<?php
declare(strict_types=1);

namespace Interaction\Support;

final class Json
{
    public static function encode(mixed $value): string
    {
        return json_encode($value, JSON_THROW_ON_ERROR | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
    }

    public static function decode(string $value): array
    {
        $decoded = json_decode($value, true, 32, JSON_THROW_ON_ERROR);
        if (!is_array($decoded)) {
            throw new \UnexpectedValueException('Invalid stored data');
        }
        return $decoded;
    }

    public static function object(string $value): array
    {
        try {
            Fault::require(str_starts_with(ltrim($value), '{'), 'invalid_json', 400);
            return self::decode($value);
        } catch (\JsonException) {
            throw new Fault('invalid_json', 400);
        }
    }
}
