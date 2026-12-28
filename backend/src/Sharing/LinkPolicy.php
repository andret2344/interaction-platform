<?php
declare(strict_types=1);

namespace YoursRemotely\Sharing;

use YoursRemotely\Support\Input;

/** Omitted or explicit null is permanent. No sentinel timestamp ever crosses the wire. */
final class LinkPolicy
{
    public static function expiry(Input $input): ?int
    {
        return isset($input->data['expiresIn']) ? time() + $input->integer('expiresIn', 60, 365 * 86400) : null;
    }

    public static function uses(Input $input): ?int
    {
        return isset($input->data['maxUses']) ? $input->integer('maxUses', 1, 1000) : null;
    }
}
