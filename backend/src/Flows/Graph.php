<?php
declare(strict_types=1);

namespace YoursRemotely\Flows;

use YoursRemotely\Delivery\Catalog;
use YoursRemotely\Support\{Fault, Input, Json};

/** Closed data model. Only explicitly listed action types and branch predicates can run. */
final readonly class Graph
{
    private const NODE_ID = '/^[A-Za-z][A-Za-z0-9_-]{0,39}$/D';
    public const MAX_NODES = 24;
    public const MAX_SECONDS = 7200;
    public const ARM_SECONDS = 600;

    public function __construct(private Catalog $catalog) {}

    /** Validate and normalize before import, save and launch. */
    public function validate(Input $input): array
    {
        $input->only('version', 'nodes')->integer('version', 1, 1);
        $items = $input->list('nodes', 3, self::MAX_NODES);
        $start = null;
        $nodes = [];
        $actions = 0;
        $required = [];
        foreach ($items as $item) {
            Fault::require(is_array($item) && !array_is_list($item), 'invalid_node');
            $node = $this->node(new Input($item));
            $id = $node['id'];
            Fault::require(!isset($nodes[$id]), 'duplicate_node', field: $id);
            $nodes[$id] = $node;
            if ($node['type'] === 'trigger') {
                Fault::require($start === null, 'invalid_trigger');
                $start = $id;
                if ($node['event'] === 'task_completed') $required[] = 'task';
            }
            if ($node['type'] === 'action') {
                $message = $node['interaction'];
                $required[] = $message['kind'];
                if ($message['kind'] === 'random') array_push($required, ...$message['config']['pool']);
                ++$actions;
            }
        }
        Fault::require($start !== null, 'invalid_trigger');
        Fault::require($actions >= 1 && $actions <= 12, 'action_limit');
        $visiting = $lengths = [];
        $maxSeconds = $this->longest($start, $nodes, $visiting, $lengths);
        Fault::require(count($lengths) === count($nodes), 'unreachable_node');
        Fault::require($maxSeconds <= self::MAX_SECONDS, 'flow_too_long');
        $seen = [];
        $this->checkBranches($start, $nodes, null, $seen);
        $definition = ['version' => 1, 'nodes' => array_values($nodes)];
        Fault::require(strlen(Json::encode($definition)) <= 32768, 'too_large', 413);
        return [
            'definition' => $definition, 'start' => $start, 'trigger' => $nodes[$start]['event'],
            'required' => array_values(array_unique($required)), 'maxSeconds' => $maxSeconds,
        ];
    }

    private function node(Input $item): array
    {
        $id = $item->pattern('id', self::NODE_ID);
        $type = $item->enum('type', ['trigger', 'action', 'delay', 'random_delay', 'condition', 'end']);
        $common = ['id', 'type', 'x', 'y'];
        $node = [
            'id' => $id, 'type' => $type, 'x' => $item->integer('x', -10000, 10000), 'y' => $item->integer('y', -10000, 10000),
        ];
        if ($type === 'end') {
            $item->only(...$common);
            return $node;
        }
        if ($type === 'condition') {
            $test = $item->enum('test', ['quiz_correct', 'option']);
            $item->only(...array_merge($common, ['test','yes','no'], $test === 'option' ? ['index'] : []));
            $node['test'] = $test;
            if ($test === 'option') $node['index'] = $item->integer('index', 0, 4);
            $node['yes'] = $item->pattern('yes', self::NODE_ID);
            $node['no'] = $item->pattern('no', self::NODE_ID);
            Fault::require($node['yes'] !== $node['no'], 'invalid_branch', field: $id);
            return $node;
        }
        $node['next'] = $item->pattern('next', self::NODE_ID);
        $common[] = 'next';
        switch ($type) {
            case 'trigger':
                $item->only(...[...$common, 'event']);
                $node['event'] = $item->enum('event', ['manual','task_completed']);
                break;
            case 'action':
                $item->only(...[...$common, 'interaction']);
                $node['interaction'] = $this->catalog->validate($item->object('interaction')->only('kind', 'config', 'duration'));
                break;
            case 'delay':
                $item->only(...[...$common, 'seconds']);
                $node['seconds'] = $item->integer('seconds', 1, 600);
                break;
            case 'random_delay':
                $item->only(...[...$common, 'min', 'max']);
                $node['min'] = $item->integer('min', 1, 599);
                $node['max'] = $item->integer('max', $node['min'] + 1, 600);
                break;
        }
        return $node;
    }

    private function outputs(array $node): array
    {
        return match ($node['type']) {
            'end' => [],
            'condition' => [$node['yes'], $node['no']],
            default => [$node['next']],
        };
    }

    /** Memoized longest path. A back edge, a missing endpoint or an invalid source fails the graph. */
    private function longest(string $id, array $nodes, array &$visiting, array &$lengths): int
    {
        Fault::require(!isset($visiting[$id]), 'cycle', field: $id);
        if (isset($lengths[$id])) return $lengths[$id];
        $node = $nodes[$id] ?? throw new Fault('missing_node', field: $id);
        $visiting[$id] = true;
        $duration = match ($node['type']) {
            'action' => $node['interaction']['duration'] + 39, // invitation + acceptance and result windows
            'trigger' => $node['event'] === 'task_completed' ? self::ARM_SECONDS : 0,
            'random_delay' => $node['max'],
            'delay' => $node['seconds'],
            default => 0,
        };
        $next = 0;
        foreach ($this->outputs($node) as $target) {
            $next = max($next, $this->longest($target, $nodes, $visiting, $lengths));
        }
        unset($visiting[$id]);
        return $lengths[$id] = $duration + $next;
    }

    /** Even after a merge, every possible previous result must support the requested comparison. */
    private function checkBranches(string $id, array $nodes, ?string $previous, array &$seen): void
    {
        $state = $id.':'.$previous;
        if (isset($seen[$state])) return;
        $seen[$state] = true;
        $node = $nodes[$id];
        if ($node['type'] === 'action') $previous = $id;
        if ($node['type'] === 'condition') {
            $last = $nodes[$previous]['interaction'] ?? [];
            $kind = $last['kind'] ?? '';
            $valid = $node['test'] === 'quiz_correct' ? $kind === 'quiz'
                : in_array($kind, ['quiz', 'choice'], true) && $node['index'] < count($last['config']['options']);
            Fault::require($valid, 'invalid_branch', field: $id);
        }
        foreach ($this->outputs($node) as $target) {
            $this->checkBranches($target, $nodes, $previous, $seen);
        }
    }
}
