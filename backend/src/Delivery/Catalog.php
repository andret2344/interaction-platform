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
        return $this->kinds($input, 'permissions', $allowEmpty);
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
            if (($field['optional'] ?? false) && !array_key_exists($key, $data->data)) continue;
            $config[$key] = match ($field['type']) {
                'url' => EffectInput::website($data->string($key, $field['min'], $field['max'], false)),
                'image' => EffectInput::watermark($data->string($key, 1, $field['max'], false)),
                'text' => $data->string($key, $field['min'], $field['max']),
                'number' => $data->integer($key, $field['min'], $field['max']),
                'select' => $data->enum($key, $field['options']),
                'list' => $data->strings($key, $field['min'], $field['max'], $field['maxLength']),
                default => throw new Fault('unknown_schema'),
            };
        }
        if ($kind === 'quiz') {
            Fault::require($config['answer'] < count($config['options']), field: 'answer');
        }
        if ($kind === 'reaction' && ($config['motion'] ?? 'solo') !== 'solo') {
            Fault::require(!isset($config['position']), field: 'position');
        }
        return compact('kind', 'config', 'duration');
    }

    public function effective(array $device, array $scope): array
    {
        return array_values(array_intersect($scope, $device, array_keys($this->modules)));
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
        return [];
    }
}
