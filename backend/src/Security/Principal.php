<?php
declare(strict_types=1);

namespace Interaction\Security;

use Interaction\Support\Fault;

final readonly class Principal
{
    public function __construct(
        public string $kind,
        public string $id,
        public string $owner,
        public int $expires,
        public ?string $link = null
    ) {}

    public function require(string ...$kinds): self
    {
        Fault::require(in_array($this->kind, $kinds, true), 'forbidden', 403);
        return $this;
    }
}
