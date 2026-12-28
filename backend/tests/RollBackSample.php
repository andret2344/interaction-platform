<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

/** Deliberately abort only the completed benchmark transaction. */
final class RollBackSample extends \RuntimeException {}
