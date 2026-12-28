<?php
declare(strict_types=1);

namespace YoursRemotely\Support;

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
            $members = 0;
            $result = (array) self::normalize($root, $members);
            Fault::require($members === self::sourceMembers($value), 'invalid_json', 400);
            return $result;
        } catch (\JsonException) {
            throw new Fault('invalid_json', 400);
        }
    }

    /**
     * In syntactically valid JSON, every colon outside a string introduces exactly one value.
     * json_decode collapses duplicate names, including aliases written with Unicode escapes.
     * Compare counts after native decoding so we never have to interpret the keys ourselves.
     */
    private static function sourceMembers(string $json): int
    {
        $count = 0;
        $quoted = false;
        $length = strlen($json);
        for ($i = 0; $i < $length; ++$i) {
            if ($quoted && $json[$i] === '\\') {
                ++$i;
            } elseif ($json[$i] === '"') {
                $quoted = !$quoted;
            } elseif (!$quoted && $json[$i] === ':') {
                ++$count;
            }
        }
        return $count;
    }

    /** Preserve empty objects and reject numeric property names that PHP would reinterpret as list indexes. */
    private static function normalize(mixed $value, int &$members): mixed
    {
        if ($value instanceof \stdClass) {
            $properties = get_object_vars($value);
            foreach ($properties as $key => $_) {
                Fault::require(is_string($key), 'invalid_json', 400);
            }
            if (!$properties) return $value;
            $members += count($properties);
            $value = $properties;
        }
        if (is_array($value)) {
            foreach ($value as $key => $child) {
                $value[$key] = self::normalize($child, $members);
            }
        }
        return $value;
    }
}
