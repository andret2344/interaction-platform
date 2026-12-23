<?php
declare(strict_types=1);

namespace Interaction\Tests;

use Interaction\Delivery\Catalog;
use Interaction\Support\{Fault, Input, Json};
use PHPUnit\Framework\TestCase;

final class CatalogTest extends TestCase
{
    public function testAllLocalizedExamplesAndDurationLimits(): void
    {
        $catalog = new Catalog();
        $items = Json::decode(file_get_contents(__DIR__.'/../../contracts/catalog.v1.json'))['interactions'];
        self::assertCount(13, $items);
        foreach ($items as $kind => $module) {
            foreach (['en', 'pl'] as $locale) {
                $data = ['kind' => $kind, 'duration' => $module['duration']['default'], 'config' => $module['examples'][$locale]];
                self::assertSame($data, array_replace($data, $catalog->validate(new Input($data))));
            }
            foreach ([$module['duration']['max'] + 1, 0, '15', true] as $duration) {
                try {
                    $catalog->validate(new Input(['duration' => $duration] + $data));
                    self::fail('Bad duration accepted');
                } catch (Fault $e) {
                    self::assertSame('duration', $e->field);
                }
            }
        }
    }

    public function testRejectsUnknownFieldsTypesAndUnsafeResults(): void
    {
        $catalog = new Catalog();
        foreach ([
            ['sound', ['clip' => 'https://invalid.local/x']],
            ['message', ['text' => "test\u{202E}"]],
            ['typing', ['phrase' => 'hello', 'command' => 'invalid']],
            ['quiz', ['question' => 'A', 'options' => ['a', 'b'], 'answer' => 3]],
            ['choice', ['question' => '?', 'options' => ['x', 'x']]],
            ['unregistered', []],
        ] as [$kind, $config]) {
            try {
                $catalog->validate(new Input(['kind' => $kind, 'duration' => 10, 'config' => $config]));
                self::fail('Invalid module accepted');
            } catch (Fault $e) {
                self::assertSame(422, $e->status);
            }
        }
        $this->expectException(Fault::class);
        $catalog->result('typing', ['phrase' => 'OK'], new Input(['keys' => 'private']));
    }
}
