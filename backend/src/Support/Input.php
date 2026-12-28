<?php
declare(strict_types=1);

namespace YoursRemotely\Support;

final readonly class Input
{
    public function __construct(public array $data) {}

    public function only(string ...$keys): self
    {
        Fault::require(!array_diff(array_keys($this->data), $keys), 'unknown_field');
        return $this;
    }

    public function string(string $key, int $min, int $max, bool $trim = true): string
    {
        $value = $this->data[$key] ?? null;
        Fault::require(is_string($value), field: $key);
        if ($trim) {
            // Keep normal scripts and emoji intact. Reject overrides and invisible-only labels.
            Fault::require(!preg_match('/[\p{Cc}\p{Zl}\p{Zp}\x{061C}\x{200E}\x{200F}\x{202A}-\x{202E}\x{2066}-\x{206F}]/u', $value), field: $key);
            $value = mb_trim($value);
            Fault::require(preg_match('/[^\p{Z}\p{C}\p{M}]/u', $value) === 1, field: $key);
        }
        $length = mb_strlen($value);
        Fault::require($length >= $min && $length <= $max, field: $key);
        return $value;
    }

    public function pattern(string $key, string $pattern, int $max = 128): string
    {
        $value = $this->string($key, 1, $max, false);
        Fault::require(preg_match($pattern, $value) === 1, field: $key);
        return $value;
    }

    public function id(string $key): string
    {
        return $this->pattern($key, '/^[a-f0-9]{32}$/D');
    }

    public function enum(string $key, array $allowed, ?string $default = null): string
    {
        $value = array_key_exists($key, $this->data) ? $this->data[$key] : $default;
        Fault::require(is_string($value) && in_array($value, $allowed, true), field: $key);
        return $value;
    }

    public function integer(string $key, int $min, int $max, ?int $default = null): int
    {
        $value = array_key_exists($key, $this->data) ? $this->data[$key] : $default;
        Fault::require(is_int($value) && $value >= $min && $value <= $max, field: $key);
        return $value;
    }

    public function flag(string $key, ?bool $default = null): bool
    {
        $value = array_key_exists($key, $this->data) ? $this->data[$key] : $default;
        Fault::require(is_bool($value), field: $key);
        return $value;
    }

    public function object(string $key): self
    {
        $value = $this->data[$key] ?? null;
        if ($value instanceof \stdClass) return new self((array) $value);
        Fault::require(is_array($value) && !array_is_list($value), field: $key);
        return new self($value);
    }

    public function list(string $key, int $min, int $max): array
    {
        $items = $this->data[$key] ?? null;
        Fault::require(is_array($items) && array_is_list($items) && count($items) >= $min && count($items) <= $max, field: $key);
        return $items;
    }

    public function strings(string $key, int $min, int $max, int $maxLength = 60): array
    {
        $items = $this->list($key, $min, $max);
        $values = array_map(fn ($v) => (new self([$key => $v]))->string($key, 1, $maxLength), $items);
        Fault::require(count(array_unique($values)) === count($values), field: $key);
        return $values;
    }
}
