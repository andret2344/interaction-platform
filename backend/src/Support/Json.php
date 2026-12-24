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
            $root = json_decode($value, false, 32, JSON_THROW_ON_ERROR);
            Fault::require($root instanceof \stdClass, 'invalid_json', 400);
            return (array) self::normalize($root);
        } catch (\JsonException) {
            throw new Fault('invalid_json', 400);
        }
    }

    /** Preserve empty objects and reject numeric property names that PHP would reinterpret as list indexes. */
    private static function normalize(mixed $value): mixed
    {
        if ($value instanceof \stdClass) {
            $properties = get_object_vars($value);
            foreach ($properties as $key => $_) {
                Fault::require(is_string($key), 'invalid_json', 400);
            }
            if (!$properties) return $value;
            return array_map(self::normalize(...), $properties);
        }
        return is_array($value) ? array_map(self::normalize(...), $value) : $value;
    }
}
