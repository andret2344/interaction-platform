<?php
declare(strict_types=1);

namespace YoursRemotely\Delivery;

use YoursRemotely\Support\{Fault, Input, Json};

final class Catalog
{
    private array $modules;

    public function __construct()
    {
        $definition = Json::decode(file_get_contents(dirname(__DIR__, 3).'/contracts/catalog.v1.json'));
        $this->modules = $definition['interactions'];
    }

    public function kinds(Input $input, string $key, bool $allowEmpty = false): array
    {
        $permissions = $input->strings($key, $allowEmpty ? 0 : 1, count($this->modules), 32);
        Fault::require($permissions === $input->data[$key] && !array_diff($permissions, array_keys($this->modules)), 'invalid_permissions');
        return $permissions;
    }

    public function permissions(Input $input, bool $allowEmpty = false): array
    {
        $permissions = $this->kinds($input, 'permissions', $allowEmpty);
        if (in_array('random', $permissions, true)) {
            $pool = $this->modules['random']['fields']['pool']['options'];
            Fault::require(count(array_intersect($pool, $permissions)) >= 2, 'random_pool_required');
        }
        return $permissions;
    }

    public function validate(Input $input): array
    {
        $kind = $input->enum('kind', array_keys($this->modules));
        $module = $this->modules[$kind];
        $limits = $module['duration'];
        $duration = $input->integer('duration', $limits['min'], $limits['max']);
        $fields = $module['fields'];
        $data = $input->object('config')->only(...array_keys($fields));
        $config = [];
        foreach ($fields as $key => $field) {
            $config[$key] = match ($field['type']) {
                'text' => $data->string($key, $field['min'], $field['max']),
                'number' => $data->integer($key, $field['min'], $field['max']),
                'select' => $data->enum($key, $field['options']),
                'list' => $data->strings($key, $field['min'], $field['max'], $field['maxLength']),
                'pool' => $data->strings($key, $field['min'], $field['max'], 32),
                default => throw new Fault('unknown_schema'),
            };
        }
        if ($kind === 'quiz') {
            Fault::require($config['answer'] < count($config['options']), field: 'answer');
        }
        if ($kind === 'random') {
            Fault::require($config['pool'] === $data->data['pool'] && !array_diff($config['pool'], $fields['pool']['options']), field: 'pool');
        }
        return compact('kind', 'config', 'duration');
    }

    public function resolve(array $interaction, array $allowed, string $locale): array
    {
        $kind = $interaction['kind'];
        Fault::require(in_array($kind, $allowed, true), 'permission_denied', 403);
        if ($kind !== 'random') {
            return $interaction + ['randomized' => false];
        }
        $pool = $interaction['config']['pool'];
        Fault::require(!array_diff($pool, $allowed), 'permission_denied', 403);
        $selected = $pool[random_int(0, count($pool) - 1)];
        return [
            'kind' => $selected, 'duration' => $interaction['duration'], 'randomized' => true,
            'config' => $this->modules[$selected]['examples'][$locale],
        ];
    }

    public function effective(array $device, array $scope, bool $rewards): array
    {
        $allowed = array_intersect($scope, $device);
        if (!$rewards) {
            $allowed = array_diff($allowed, ['points']);
        }
        if (count(array_intersect($allowed, $this->modules['random']['fields']['pool']['options'])) < 2) {
            $allowed = array_diff($allowed, ['random']);
        }
        return array_values($allowed);
    }

    public function result(string $kind, array $config, Input $input): array
    {
        if ($kind === 'quiz' || $kind === 'choice') {
            $index = $input->only('index')->integer('index', 0, count($config['options']) - 1);
            return $kind === 'quiz' ? ['index' => $index, 'correct' => $index === $config['answer']] : ['index' => $index];
        }
        if ($kind === 'click') {
            return ['count' => $input->only('count')->integer('count', $config['target'], $config['target'])];
        }
        // Typed phrases and other in-app keystrokes never leave the device.
        $input->only();
        return $kind === 'points' ? ['awarded' => $config['amount']] : [];
    }
}
