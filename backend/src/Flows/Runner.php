<?php
declare(strict_types=1);

namespace YoursRemotely\Flows;

use YoursRemotely\Delivery\{Access, Lifecycle, Requests};
use YoursRemotely\Support\{Database, Fault, Json, Secrets};

/** The only executor. There is no script runtime or user-provided function. */
final readonly class Runner
{
    public function __construct(
        private Database $db,
        private Access $access,
        private Lifecycle $life,
        private Requests $requests,
    ) {}

    /** Single gateway worker. Recheck each row under participant locks even with overlapping ticks. */
    public function tick(): void
    {
        $now = time();
        $due = $this->db->all(
            "SELECT id, owner_id, sender_id FROM flow_runs WHERE status = 'running' AND (wake_at <= ? OR expires_at <= ?)
             ORDER BY wake_at, id LIMIT 24", [$now, $now]
        );
        $until = microtime(true) + 0.2;
        foreach ($due as $candidate) {
            $this->advance($candidate);
            if (microtime(true) >= $until) break;
        }
    }

    private function advance(array $candidate): void
    {
        $this->db->transaction(function () use ($candidate) {
            $id = $candidate['id'];
            try {
                $this->db->lockUsers($candidate['sender_id'], $candidate['owner_id']);
            } catch (Fault $error) {
                if ($error->error === 'not_found') return; // Participant deletion cascades to runs.
                throw $error;
            }
            $run = $this->db->one("SELECT * FROM flow_runs WHERE id = ? AND status = 'running' FOR UPDATE", [$id]);
            if (!$run) return;
            $now = time();
            if ($run['expires_at'] <= $now) {
                $this->life->stopRun($id, 'deadline', 'expired');
                return;
            }
            if ($run['wake_at'] > $now) return;
            // A saved graph and a grant cannot keep a signed-out browser's run alive.
            if (!$this->db->value('SELECT 1 FROM flow_origins o JOIN sessions s ON s.id = o.session_id
                WHERE o.run_id = ? AND s.user_id = ? AND s.expires_at > ?', [$id, $run['sender_id'], $now])) {
                $this->life->stopRun($id, 'session_revoked');
                return;
            }
            try {
                $snapshot = Json::decode($run['definition']);
                $scope = $this->access->scope($run['grant_id'], null, $run['sender_id']);
                Fault::require($scope['allow_flows'] && $scope['owner_id'] === $run['owner_id']
                    && !array_diff($snapshot['required'], $scope['allowed']), 'permission_denied', 403);
                Fault::require($scope['online'] && $scope['generation'] === $run['generation']
                    && $scope['device_id'] === $run['device_id'], 'device_unavailable', 409);
                $this->execute($run, $snapshot, $now);
            } catch (Fault $error) {
                $status = match ($error->error) {
                    'permission_denied', 'paused', 'device_unavailable', 'rejected', 'cancelled' => 'cancelled',
                    'expired', 'permission_expired' => 'expired',
                    default => 'failed',
                };
                $this->life->stopRun($id, $error->error, $status);
            }
        });
    }

    private function log(array $run, string $event, ?int $seconds = null): void
    {
        $this->db->changed($run['owner_id'], $run['sender_id']);
        $this->db->execute(
            'INSERT INTO flow_events (run_id, node_id, event, seconds, occurred_at) VALUES (?,?,?,?,?)',
            [$run['id'], $run['node_id'], $event, $seconds, time()]
        );
    }

    private function persist(array $run, int $wake): void
    {
        $updated = $this->db->execute(
            "UPDATE flow_runs SET steps = ?, node_id = ?, waiting_id = ?, last_result = ?, wake_at = ?, updated_at = ?
             WHERE id = ? AND status = 'running'",
            [$run['steps'], $run['node_id'], $run['waiting_id'], $run['last_result'], $wake, time(), $run['id']]
        );
        Fault::require($updated === 1, 'state_changed', 409);
    }

    /** Observe only the first new, independent task after arming. Never attach to a prior or automated task. */
    private function triggered(array $run, int $watermark, int $now): bool
    {
        Fault::require($now < $run['created_at'] + Graph::ARM_SECONDS, 'expired', 410);
        $task = $this->db->one(
            "SELECT i.status FROM interactions i JOIN transitions t ON t.interaction_id = i.id
             WHERE i.grant_id = ? AND i.generation = ? AND i.owner_id = ? AND i.sender_id = ?
               AND i.kind = 'task' AND i.run_id IS NULL AND t.status = 'requested' AND t.id > ?
             ORDER BY t.id LIMIT 1",
            [$run['grant_id'], $run['generation'], $run['owner_id'], $run['sender_id'], $watermark]
        );
        return $task !== null && $this->completed($task['status']);
    }

    private function completed(string $status): bool
    {
        return match ($status) {
            'requested', 'accepted', 'executing' => false,
            'completed' => true,
            'cancelled', 'expired', 'rejected' => throw new Fault($status, 409),
            default => throw new Fault('invalid_state', 409),
        };
    }

    /** At most one action per transaction. Advance past a request only on a verified completion. */
    private function execute(array $run, array $snapshot, int $now): void
    {
        $nodes = array_column($snapshot['graph']['nodes'], null, 'id');
        if ($run['waiting_id']) {
            $request = $this->db->one(
                'SELECT kind, status, result FROM interactions WHERE id = ? AND run_id = ? AND generation = ?',
                [$run['waiting_id'], $run['id'], $run['generation']]
            ) ?? throw new Fault('invalid_state', 409);
            if (!$this->completed($request['status'])) {
                $this->persist($run, $now + 1);
                return;
            }
            $this->log($run, $request['kind'] === 'task' ? 'task_completed' : 'action_completed');
            $run['last_result'] = $request['result'];
            $run['waiting_id'] = null;
            $run['node_id'] = $nodes[$run['node_id']]['next'];
        }
        while ($run['steps'] < Graph::MAX_NODES) {
            $node = $nodes[$run['node_id']] ?? throw new Fault('invalid_node');
            if ($node['type'] === 'trigger' && $node['event'] === 'task_completed') {
                if (!$this->triggered($run, $snapshot['triggerAfter'], $now)) {
                    $this->persist($run, $now + 1);
                    return;
                }
                $this->log($run, 'task_completed');
            }
            ++$run['steps'];
            switch ($node['type']) {
                case 'trigger':
                    $run['node_id'] = $node['next'];
                    break;
                case 'delay':
                case 'random_delay':
                    $delay = $node['type'] === 'delay' ? $node['seconds'] : random_int($node['min'], $node['max']);
                    $this->log($run, $node['type'], $delay);
                    $run['node_id'] = $node['next'];
                    $this->persist($run, $now + $delay);
                    return;
                case 'action':
                    $request = $this->requests->submit($run['grant_id'], null, $run['sender_id'], $node['interaction'],
                        Secrets::id(), $run['id'], $run['generation'], $run['expires_at']);
                    $this->log($run, 'requested');
                    $run['waiting_id'] = $request['id'];
                    $this->persist($run, $now + 1);
                    return;
                case 'condition':
                    $result = Json::decode($run['last_result'] ?? '{}');
                    $yes = match ($node['test']) {
                        'coin_flip' => random_int(0, 1) === 1,
                        'quiz_correct' => ($result['correct'] ?? throw new Fault('invalid_branch')) === true,
                        'option' => ($result['index'] ?? throw new Fault('invalid_branch')) === $node['index'],
                        default => throw new Fault('invalid_branch'),
                    };
                    $this->log($run, $yes ? 'yes' : 'no');
                    $run['node_id'] = $yes ? $node['yes'] : $node['no'];
                    break;
                case 'end':
                    $this->log($run, 'completed');
                    $this->persist($run, $now);
                    $this->life->stopRun($run['id'], null, 'completed');
                    return;
                default:
                    throw new Fault('invalid_node');
            }
        }
        throw new Fault('step_limit');
    }
}
