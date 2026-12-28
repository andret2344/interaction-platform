<?php
declare(strict_types=1);

namespace YoursRemotely\Support;

/** The only exception type whose public code may cross the HTTP/WS boundary. */
final class Fault extends \RuntimeException
{
    public function __construct(
        public readonly string $error,
        public readonly int $status = 422,
        public readonly ?string $field = null,
        public readonly ?int $retryAfter = null
    ) {
        parent::__construct($error);
    }

    public static function require(bool $valid, string $code = 'invalid_input', int $status = 422, ?string $field = null): void
    {
        if (!$valid) {
            throw new self($code, $status, $field);
        }
    }
}
