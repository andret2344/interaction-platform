<?php
declare(strict_types=1);

namespace YoursRemotely\Support;

use PDO;
use PDOException;
use PDOStatement;

final class Database
{
    private PDO $pdo;

    /** @var array<string,true> */
    private array $changed = [];

    /** @param ?\Closure(list<string>):void $postCommit */
    public function __construct(Config $config, private readonly ?\Closure $postCommit = null)
    {
        $this->pdo = new PDO($config->dsn, $config->user, $config->password, [
            PDO::ATTR_ERRMODE => PDO::ERRMODE_EXCEPTION,
            PDO::ATTR_DEFAULT_FETCH_MODE => PDO::FETCH_ASSOC,
            PDO::ATTR_EMULATE_PREPARES => false,
            PDO::ATTR_TIMEOUT => 3,
            \Pdo\Mysql::ATTR_MULTI_STATEMENTS => false,
        ]);
        $this->execute('SET SESSION TRANSACTION ISOLATION LEVEL READ COMMITTED');
        $this->execute('SET SESSION innodb_lock_wait_timeout = 4');
    }

    private function query(string $sql, array $params): PDOStatement
    {
        $stmt = $this->pdo->prepare($sql);
        foreach (array_values($params) as $index => $value) {
            $type = match (true) {
                is_null($value) => PDO::PARAM_NULL,
                is_bool($value), is_int($value) => PDO::PARAM_INT,
                default => PDO::PARAM_STR,
            };
            $stmt->bindValue($index + 1, is_bool($value) ? (int) $value : $value, $type);
        }
        $stmt->execute();
        return $stmt;
    }

    public function one(string $sql, array $params = []): ?array
    {
        return $this->query($sql, $params)->fetch() ?: null;
    }

    public function all(string $sql, array $params = []): array
    {
        return $this->query($sql, $params)->fetchAll();
    }

    public function value(string $sql, array $params = []): mixed
    {
        return $this->query($sql, $params)->fetchColumn();
    }

    public function execute(string $sql, array $params = []): int
    {
        return $this->query($sql, $params)->rowCount();
    }

    /** Serialize consent changes and delivery on the same account rows, in stable order. */
    public function lockUsers(string ...$ids): void
    {
        sort($ids, SORT_STRING);
        foreach (array_unique($ids) as $id) {
            if (!$this->value('SELECT id FROM users WHERE id = ? FOR UPDATE', [$id])) {
                throw new Fault('not_found', 404);
            }
        }
    }

    /** @template T
     *  @param callable(): T $operation
     *  @return T
     */
    public function transaction(callable $operation): mixed
    {
        if ($this->pdo->inTransaction()) {
            return $operation();
        }
        // The outermost finally resets the change set on both success and rollback.
        $this->pdo->beginTransaction();
        try {
            $result = $operation();
            $owners = array_keys($this->changed);
            if ($owners) {
                // Commit an O(1) change marker with the write instead of scanning a user's entire history on each heartbeat.
                $ids = implode(',', array_fill(0, count($owners), '?'));
                $this->execute("UPDATE activity_versions SET revision = revision + 1 WHERE owner_id IN ($ids) ORDER BY owner_id", $owners);
            }
            $this->pdo->commit();
        } catch (\Throwable $e) {
            $this->rollbackIfActive();
            if ($e instanceof PDOException && ($e->errorInfo[1] ?? null) === 1062) {
                throw new Fault('conflict', 409);
            }
            throw $e;
        } finally {
            $this->changed = [];
        }
        // A notification failure cannot turn a committed operation into an ambiguous API error.
        if ($owners && $this->postCommit) {
            try { ($this->postCommit)($owners); }
            catch (\Throwable) { error_log('Live change notification unavailable. Using periodic refresh.'); }
        }
        return $result;
    }

    public function changed(?string ...$owners): void
    {
        if (!$this->pdo->inTransaction()) throw new \LogicException('Mark changes inside the transaction');
        foreach ($owners as $owner) if ($owner !== null) $this->changed[$owner] = true;
    }

    private function rollbackIfActive(): void
    {
        if ($this->pdo->inTransaction()) {
            $this->pdo->rollBack();
        }
    }

    /** Context only ever includes identifiers, counts and enumerated actions. */
    public function audit(string $owner, string $event, ?string $subject = null, array $context = []): void
    {
        $this->changed($owner);
        $this->execute(
            'INSERT INTO audit (owner_id, event, subject_id, context, occurred_at) VALUES (?, ?, ?, ?, ?)',
            [$owner, $event, $subject, Json::encode((object) $context), time()]
        );
    }
}
