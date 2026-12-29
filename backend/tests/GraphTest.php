<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Delivery\Catalog;
use YoursRemotely\Flows\Graph;
use YoursRemotely\Support\{Fault, Input, Json};
use PHPUnit\Framework\TestCase;

final class GraphTest extends TestCase
{
    private function example(string $name = 'quiz-break'): array
    {
        return Json::decode(file_get_contents(dirname(__DIR__, 2).'/contracts/examples/'.$name.'.json'));
    }

    private function rejected(array $graph, ?string $expected = null): void
    {
        try {
            (new Graph(new Catalog()))->validate(new Input($graph));
            self::fail('Unsafe graph was accepted');
        } catch (Fault $error) {
            self::assertSame($expected ?? 'invalid_input', $error->error);
        }
    }

    public function testExamplesAreVersionedNormalizedAndBounded(): void
    {
        $service = new Graph(new Catalog());
        foreach (['quiz-break','water-break','surprise','task-cheer'] as $name) {
            $input = $this->example($name);
            $result = $service->validate(new Input($input));
            self::assertEquals($input, $result['definition']);
            self::assertSame('start', $result['start']);
            self::assertGreaterThan(0, $result['maxSeconds']);
            self::assertLessThanOrEqual(7200, $result['maxSeconds']);
        }
        self::assertSame(['task','reaction'], $result['required']);
        self::assertSame('task_completed', $result['trigger']);
    }

    public function testRejectsCyclesMalformedEdgesUnknownFieldsAndInvalidDecisionSources(): void
    {
        $input = $this->example();
        $alter = function (int $index, array $fields, ?string $code = null) use ($input) {
            $test = $input;
            $test['nodes'][$index] = $fields + $test['nodes'][$index];
            $this->rejected($test, $code);
        };
        $this->rejected(['version' => 2] + $input);
        $this->rejected(['code' => 'unknown'] + $input, 'unknown_field');
        $this->rejected(['version' => 1, 'nodes' => array_fill(0, 25, $input['nodes'][1])]);
        $alter(0, ['event' => 'on_desktop_activity']);
        $alter(1, ['id' => '__proto__']);
        $alter(1, ['x' => 10001]);
        $alter(1, ['type' => 'script']);
        $alter(1, ['interaction' => ['url' => 'invalid'] + $input['nodes'][1]['interaction']], 'unknown_field');
        $alter(1, ['interaction' => ['duration' => 5000] + $input['nodes'][1]['interaction']]);
        $alter(1, ['next' => 'gone'], 'missing_node');
        $alter(1, ['next' => 'question'], 'cycle');
        $alter(1, ['next' => 'finish'], 'unreachable_node');
        $alter(2, ['yes' => 'start'], 'cycle');
        $alter(2, ['no' => 'celebrate'], 'invalid_branch');
        $alter(2, ['test' => 'option', 'index' => 4], 'invalid_branch');
        $alter(1, ['interaction' => $input['nodes'][3]['interaction']], 'invalid_branch');
        $alter(3, ['id' => 'hint'], 'duplicate_node');
        $alter(4, ['type' => 'end'], 'unknown_field');
        $two = $input;
        $two['nodes'][] = ['id' => 'other'] + $input['nodes'][0];
        $this->rejected($two, 'invalid_trigger');
        $large = $input;
        foreach ([1,3] as $idx) {
            $large['nodes'][$idx]['interaction'] = ['kind' => 'focus', 'duration' => 3600, 'config' => ['label' => 'Study']];
        }
        $this->rejected($large, 'flow_too_long');
        $random = $this->example('task-cheer');
        $random['nodes'][1]['min'] = 7;
        $this->rejected($random);
    }
}
