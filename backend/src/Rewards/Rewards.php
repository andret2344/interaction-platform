<?php
declare(strict_types=1);

namespace YoursRemotely\Rewards;

use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Support\{Database, Fault, Input, Json, Secrets};

/** A private, voluntary points book. The balance is always the sum of immutable postings. */
final readonly class Rewards
{
    public function __construct(private Database $db, private Auth $auth, private Limiter $limits) {}

    private function lock(Principal $actor, bool $requireEnabled = true): void
    {
        $this->db->lockUsers($actor->owner);
        $this->auth->current($actor);
        if ($requireEnabled) $this->enabled($actor->owner);
    }

    private function enabled(string $owner): void
    {
        Fault::require((bool) $this->db->value('SELECT rewards_enabled FROM users WHERE id = ?', [$owner]), 'rewards_disabled', 403);
    }

    private function totals(string $owner): array
    {
        $total = $this->db->one(
            'SELECT COALESCE(SUM(points),0) balance, COALESCE(SUM(GREATEST(0,points)),0) earned FROM ledger WHERE owner_id = ?',
            [$owner]
        );
        return ['balance' => (int) $total['balance'], 'earned' => (int) $total['earned']];
    }

    private function present(array $row): array
    {
        $data = [
            'id' => $row['id'], 'label' => $row['label'], 'cost' => $row['cost'],
            'achievement' => (bool) $row['achievement'], 'createdAt' => $row['created_at'],
            'claimed' => (bool) $row['claimed'],
        ];
        // Optimistic comparison prevents claiming a definition that changed since it was displayed.
        return $data + ['version' => Secrets::digest(Json::encode($data))];
    }

    private const DEFINITIONS = "SELECT r.*, EXISTS (
        SELECT 1 FROM ledger l WHERE l.owner_id = r.owner_id AND l.source = 'achievement' AND l.source_id = r.id
    ) claimed FROM rewards r WHERE r.owner_id = ?";

    private function definition(string $owner, string $id): array
    {
        $row = $this->db->one(self::DEFINITIONS.' AND r.id = ?', [$owner, $id]) ?? throw new Fault('not_found', 404);
        return $this->present($row);
    }

    public function summary(Principal $actor): array
    {
        return $this->db->transaction(function () use ($actor) {
            $this->lock($actor, false);
            $items = $this->db->all(self::DEFINITIONS.' ORDER BY r.cost, r.label, r.id', [$actor->owner]);
            return $this->totals($actor->owner) + [
                'rewards' => array_map($this->present(...), $items),
            ] + $this->history($actor, new Input([]));
        });
    }

    public function history(Principal $actor, Input $input): array
    {
        $input->only('before');
        $cursor = isset($input->data['before']) ? $input->pattern('before', '/^[1-9][0-9]{0,18}$/D') : null;
        $rows = $this->db->all(
            'SELECT CAST(id AS CHAR) id, source, points, label, created_at createdAt FROM ledger WHERE owner_id = ?'
            .($cursor === null ? '' : ' AND ledger.id < ?').' ORDER BY ledger.id DESC LIMIT 51',
            $cursor === null ? [$actor->owner] : [$actor->owner, $cursor]
        );
        return ['entries' => array_slice($rows, 0, 50), 'next' => count($rows) > 50 ? $rows[49]['id'] : null];
    }

    public function save(Principal $actor, Input $input, ?string $edit = null): array
    {
        $owner = $actor->owner;
        $this->limits->take('reward-write', $owner, 30);
        $input->only('label', 'cost', 'achievement', ...($edit ? ['version'] : []));
        $label = $input->string('label', 1, 60);
        $cost = $input->integer('cost', 1, 1000000);
        $achievement = $input->flag('achievement');
        return $this->db->transaction(function () use ($actor, $owner, $input, $edit, $label, $cost, $achievement) {
            $this->lock($actor);
            $id = $edit ?? Secrets::id();
            if ($edit) {
                $item = $this->unchanged($owner, $id, $input);
                Fault::require(!$item['claimed'], 'already_claimed', 409);
                $this->db->execute('UPDATE rewards SET label = ?, cost = ?, achievement = ? WHERE id = ? AND owner_id = ?',
                    [$label, $cost, $achievement, $id, $owner]);
            } else {
                $count = $this->db->value('SELECT COUNT(*) FROM rewards WHERE owner_id = ?', [$owner]);
                Fault::require($count < 100, 'reward_limit', 409);
                $this->db->execute('INSERT INTO rewards (id, owner_id, label, cost, achievement, created_at) VALUES (?,?,?,?,?,?)',
                    [$id, $owner, $label, $cost, $achievement, time()]);
            }
            $this->db->audit($owner, 'reward_saved', $id);
            return $this->definition($owner, $id);
        });
    }

    public function delete(Principal $actor, string $id): array
    {
        return $this->db->transaction(function () use ($actor, $id) {
            $this->lock($actor, false);
            $count = $this->db->execute('DELETE FROM rewards WHERE owner_id = ? AND id = ?', [$actor->owner, $id]);
            Fault::require($count === 1, 'not_found', 404);
            $this->db->audit($actor->owner, 'reward_deleted', $id);
            return ['id' => $id];
        });
    }

    private function unchanged(string $owner, string $id, Input $input): array
    {
        $item = $this->definition($owner, $id);
        $version = $input->pattern('version', '/^[a-f0-9]{64}$/D');
        Fault::require($version === $item['version'], 'reward_changed', 409);
        return $item;
    }

    private function post(string $owner, string $source, string $sourceId, int $points, string $label): void
    {
        $this->db->execute(
            'INSERT INTO ledger (owner_id, source, source_id, points, label, created_at) VALUES (?,?,?,?,?,?)',
            [$owner, $source, $sourceId, $points, $label, time()]
        );
    }

    /** Called under the same recipient lock and transaction as the desktop completion. */
    public function interaction(string $owner, string $id, bool $flow, int $amount, string $label): void
    {
        $this->enabled($owner);
        Fault::require($amount >= 1 && $amount <= 100, field: 'amount');
        $this->post($owner, $flow ? 'flow' : 'interaction', $id, $amount, $label);
    }

    public function manual(Principal $actor, Input $input): array
    {
        $this->limits->take('manual', $actor->owner, 20);
        $input->only('requestId', 'amount', 'label');
        $requestId = $input->id('requestId');
        $amount = $input->integer('amount', 1, 100);
        $label = $input->string('label', 1, 80);
        return $this->db->transaction(function () use ($actor, $requestId, $amount, $label) {
            $this->lock($actor);
            $this->post($actor->owner, 'manual', $requestId, $amount, $label);
            $this->db->audit($actor->owner, 'manual_points', $requestId);
            return $this->totals($actor->owner);
        });
    }

    public function claim(Principal $actor, string $id, Input $input): array
    {
        $owner = $actor->owner;
        $this->limits->take('claim', $owner, 20);
        $requestId = $input->only('requestId', 'version')->id('requestId');
        return $this->db->transaction(function () use ($actor, $owner, $id, $input, $requestId) {
            $this->lock($actor);
            $item = $this->unchanged($owner, $id, $input);
            $totals = $this->totals($owner);
            if ($item['achievement']) {
                Fault::require(!$item['claimed'], 'already_claimed', 409);
                Fault::require($totals['earned'] >= $item['cost'], 'insufficient_points', 409);
                $this->post($owner, 'achievement', $id, 0, $item['label']);
            } else {
                Fault::require($totals['balance'] >= $item['cost'], 'insufficient_points', 409);
                $this->post($owner, 'redeem', $id.$requestId, -$item['cost'], $item['label']);
            }
            $this->db->audit($owner, 'reward_claimed', $id);
            return $this->totals($owner);
        });
    }
}
