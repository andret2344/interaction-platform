<?php
declare(strict_types=1);

namespace YoursRemotely\Flows;

use YoursRemotely\Delivery\{Access, Lifecycle};
use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Support\{Database, Fault, Input, Json, Secrets};

/** Definitions belong to the author. A run can be stopped by either participant. */
final readonly class Flows
{
    public function __construct(
        private Database $db,
        private Auth $auth,
        private Limiter $limits,
        private Graph $graph,
        private Access $access,
        private Lifecycle $life
    ) {}

    private function present(array $row, bool $includeDefinition = true): array
    {
        $validated = $this->graph->validate(new Input(Json::decode($row['definition'])));
        $revision = Secrets::digest(Json::encode([$row['label'], $validated['definition']]));
        $summary = [
            'id' => $row['id'], 'label' => $row['label'], 'updatedAt' => $row['updated_at'], 'revision' => $revision,
            'required' => $validated['required'], 'trigger' => $validated['trigger'], 'maxSeconds' => $validated['maxSeconds'],
            'nodeCount' => count($validated['definition']['nodes']),
        ];
        return $includeDefinition ? $summary + ['definition' => $validated['definition']] : $summary;
    }

    public function list(Principal $actor): array
    {
        $rows = $this->db->all('SELECT * FROM flows WHERE owner_id = ? ORDER BY updated_at DESC, id', [$actor->owner]);
        return ['flows' => array_map(fn (array $row) => $this->present($row, false), $rows)];
    }

    public function get(Principal $actor, string $id): array
    {
        $row = $this->db->one('SELECT * FROM flows WHERE id = ? AND owner_id = ?', [$id, $actor->owner]);
        return $this->present($row ?? throw new Fault('not_found', 404));
    }

    public function validate(Principal $actor, Input $input): array
    {
        $this->limits->take('flow-validate', $actor->owner, 80);
        return $this->graph->validate($input->only('definition')->object('definition'));
    }

    private function current(Principal $actor, string $id, Input $input): array
    {
        $flow = $this->get($actor, $id);
        $revision = $input->pattern('revision', '/^[a-f0-9]{64}$/D');
        Fault::require($revision === $flow['revision'], 'flow_changed', 409);
        return $flow;
    }

    public function save(Principal $actor, Input $input, ?string $edit = null): array
    {
        $this->limits->take('flow-save', $actor->owner, 40);
        $input->only('label', 'definition', ...($edit ? ['revision'] : []));
        $label = $input->string('label', 1, 60);
        $definition = Json::encode($this->graph->validate($input->object('definition'))['definition']);
        return $this->db->transaction(function () use ($actor, $input, $edit, $label, $definition) {
            $owner = $actor->owner;
            $this->db->lockUsers($owner);
            $this->auth->current($actor);
            $id = $edit ?? Secrets::id();
            if ($edit) {
                $this->current($actor, $id, $input);
                $this->db->execute('UPDATE flows SET label = ?, definition = ?, updated_at = ? WHERE id = ? AND owner_id = ?',
                    [$label, $definition, time(), $id, $owner]);
            } else {
                $count = $this->db->value('SELECT COUNT(*) FROM flows WHERE owner_id = ?', [$owner]);
                Fault::require($count < 40, 'flow_limit', 409);
                $this->db->execute('INSERT INTO flows (id, owner_id, label, definition, updated_at) VALUES (?,?,?,?,?)',
                    [$id, $owner, $label, $definition, time()]);
            }
            $this->db->audit($owner, 'flow_saved', $id);
            return $this->get($actor, $id);
        });
    }

    public function delete(Principal $actor, string $id): array
    {
        return $this->db->transaction(function () use ($actor, $id) {
            $this->db->lockUsers($actor->owner);
            $this->auth->current($actor);
            $this->get($actor, $id);
            $running = $this->db->value("SELECT 1 FROM flow_runs WHERE flow_id = ? AND status = 'running'", [$id]);
            Fault::require(!$running, 'active_flow', 409);
            foreach ($this->db->all('SELECT DISTINCT owner_id FROM flow_runs WHERE flow_id = ?', [$id]) as $recipient) {
                $this->db->changed($recipient['owner_id']);
            }
            $this->db->execute('DELETE FROM flows WHERE owner_id = ? AND id = ?', [$actor->owner, $id]);
            $this->db->audit($actor->owner, 'flow_deleted', $id);
            return ['id' => $id];
        });
    }

    public function start(Principal $actor, string $id, Input $input): array
    {
        $actor->require('member');
        $sender = $actor->owner;
        $this->limits->take('flow-start', $sender, 8);
        $input->only('grantId', 'requestId', 'revision');
        $grantId = $input->id('grantId');
        $key = Secrets::digest($sender.':'.$input->id('requestId'));
        $owner = $this->access->target($grantId, false)['owner_id'];
        return $this->db->transaction(function () use ($actor, $input, $id, $sender, $owner, $grantId, $key) {
            $this->db->lockUsers($sender, $owner);
            $this->auth->current($actor);
            $flow = $this->current($actor, $id, $input);
            $graph = $this->graph->validate(new Input($flow['definition']));
            $scope = $this->access->scope($grantId, null, $sender);
            Fault::require($scope['allow_flows'] && !array_diff($graph['required'], $scope['allowed']), 'permission_denied', 403);
            Fault::require((bool) $scope['online'], 'device_unavailable', 409);
            Fault::require(!$this->db->value('SELECT 1 FROM flow_launches WHERE request_key = ?', [$key]), 'duplicate_request', 409);
            $active = $this->db->value(
                "SELECT COUNT(*) FROM flow_runs WHERE status = 'running' AND (sender_id = ? OR owner_id = ?)",
                [$sender, $owner]
            );
            $deviceBusy = $this->db->value("SELECT 1 FROM flow_runs WHERE status = 'running' AND device_id = ?", [$scope['device_id']]);
            Fault::require(!$deviceBusy && $active < 3, 'busy', 409);
            $now = time();
            $runId = Secrets::id();
            $expires = min($actor->expires, $scope['expires_at'], $now + min(Graph::MAX_SECONDS, $graph['maxSeconds'] + 90));
            Fault::require($expires > $now + 1, 'permission_expired', 410);
            // Snapshot edits cannot modify active work. A task trigger sees only new manual requests on this grant.
            $snapshot = [
                'label' => $flow['label'], 'graph' => $graph['definition'], 'required' => $graph['required'],
                'triggerAfter' => (int) $this->db->value('SELECT COALESCE(MAX(id), 0) FROM transitions'),
            ];
            $this->db->execute(
                "INSERT INTO flow_runs (id, flow_id, owner_id, sender_id, device_id, generation, grant_id, definition,
                 node_id, status, wake_at, expires_at, created_at, updated_at) VALUES (?,?,?,?,?,?,?,?,?,'running',?,?,?,?)",
                [$runId, $id, $owner, $sender, $scope['device_id'], $scope['generation'], $grantId, Json::encode($snapshot),
                 $graph['start'], $now, $expires, $now, $now]
            );
            $this->db->execute('INSERT INTO flow_launches (request_key, run_id) VALUES (?,?)', [$key, $runId]);
            $this->db->execute('INSERT INTO flow_origins (run_id, session_id) VALUES (?,?)', [$runId, $actor->id]);
            $this->db->execute('INSERT INTO flow_events (run_id, node_id, event, occurred_at) VALUES (?,?,?,?)',
                [$runId, $graph['start'], $graph['trigger'] === 'manual' ? 'started' : 'armed', $now]);
            foreach ([$owner,$sender] as $user) $this->db->audit($user, 'flow_started', $runId);
            return ['id' => $runId, 'expiresAt' => $expires];
        });
    }

    private const RUNS = "SELECT r.id, r.flow_id, r.sender_id, r.owner_id, r.status, r.steps, r.created_at, r.updated_at,
        r.expires_at, r.wake_at, r.reason, r.waiting_id, r.node_id, s.handle sender, u.handle recipient,
        r.status = 'running' AND r.steps = 0 AND
          EXISTS (SELECT 1 FROM flow_events e WHERE e.run_id = r.id AND e.event = 'armed') AS armed,
        JSON_UNQUOTE(JSON_EXTRACT(r.definition,'$.label')) label
        FROM flow_runs r JOIN users s ON s.id = r.sender_id JOIN users u ON u.id = r.owner_id
        WHERE (r.sender_id = ? OR r.owner_id = ?)";

    private function run(Principal $actor, string $id): array
    {
        return $this->db->one(self::RUNS.' AND r.id = ?', [$actor->owner, $actor->owner, $id]) ?? throw new Fault('not_found', 404);
    }

    private function summary(Principal $actor, array $row): array
    {
        $sender = $actor->owner === $row['sender_id'];
        return [
            'id' => $row['id'], 'flowId' => $sender ? $row['flow_id'] : null, 'label' => $sender ? $row['label'] : null,
            'peer' => $sender ? $row['recipient'] : $row['sender'], 'direction' => $sender ? 'outgoing' : 'incoming',
            'status' => $row['status'], 'steps' => $row['steps'], 'reason' => $row['reason'],
            'createdAt' => $row['created_at'], 'updatedAt' => $row['updated_at'], 'expiresAt' => $row['expires_at'],
            'wakeAt' => $row['wake_at'], 'waiting' => (bool) $row['waiting_id'], 'armed' => (bool) $row['armed'],
            'nodeId' => $sender ? $row['node_id'] : null,
        ];
    }

    public function history(Principal $actor): array
    {
        $rows = $this->db->all(self::RUNS." ORDER BY (r.status = 'running') DESC, r.created_at DESC, r.id LIMIT 100",
            [$actor->owner, $actor->owner]);
        return ['runs' => array_map(fn ($row) => $this->summary($actor, $row), $rows)];
    }

    public function details(Principal $actor, string $id): array
    {
        $row = $this->run($actor, $id);
        $events = $this->db->all(
            'SELECT IF(?, node_id, NULL) nodeId, event, seconds, occurred_at occurredAt FROM flow_events WHERE run_id = ? ORDER BY id',
            [$actor->owner === $row['sender_id'], $id]
        );
        return $this->summary($actor, $row) + ['events' => $events];
    }

    public function stop(Principal $actor, string $id): array
    {
        $candidate = $this->run($actor, $id);
        return $this->db->transaction(function () use ($actor, $candidate, $id) {
            $this->db->lockUsers($candidate['sender_id'], $candidate['owner_id']);
            $this->auth->current($actor);
            if ($this->run($actor, $id)['status'] === 'running') {
                $this->life->stopRun($id, 'withdrawn');
                foreach ([$candidate['sender_id'], $candidate['owner_id']] as $user) $this->db->audit($user, 'flow_stopped', $id);
            }
            return $this->summary($actor, $this->run($actor, $id));
        });
    }
}
