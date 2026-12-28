<?php
declare(strict_types=1);

namespace YoursRemotely\Security;

use YoursRemotely\Support\Fault;

final readonly class Principal
{
    public function __construct(
        public string $kind,
        public string $id,
        public string $owner,
        public int $expires,
        public ?string $link = null
    ) {}

    /** A native account session can only grant new rights on its own receiver. */
    public function authorizeTarget(string $deviceId): void
    {
        Fault::require($this->kind === 'member' || ($this->kind === 'desktop' && $this->id === $deviceId), 'forbidden', 403);
    }

    public function require(string ...$kinds): self
    {
        Fault::require(in_array($this->kind, $kinds, true), 'forbidden', 403);
        return $this;
    }
}
