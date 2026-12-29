<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use YoursRemotely\Delivery\Catalog;
use YoursRemotely\Support\{Fault, Input, Json};
use PHPUnit\Framework\TestCase;

final class CatalogTest extends TestCase
{
    public function testAllLocalizedExamplesAndDurationLimits(): void
    {
        $catalog = new Catalog();
        $items = Json::decode(file_get_contents(__DIR__.'/../../contracts/catalog.v1.json'))['interactions'];
        self::assertCount(11, $items);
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

    public function testPreserveObjectBoundariesAndUnicode(): void
    {
        $body = new Input(Json::object('{"result":{},"list":[],"note":" Dzięki 👩‍🚀 "}'));
        self::assertSame([], $body->object('result')->only()->data);
        self::assertSame([], $body->list('list', 0, 3));
        self::assertSame("Dzięki 👩‍🚀", $body->string('note', 1, 20));
        foreach (['[]','false','', '{"values":{"0":"a"}}', str_repeat('{"f":', 64).'0'.str_repeat('}',64)] as $text) {
            try {
                Json::object($text);
                self::fail('An invalid JSON object was accepted');
            } catch (Fault $e) { self::assertSame(400, $e->status); }
        }
        $this->expectException(Fault::class);
        $body->object('list');
    }

    public function testRejectsUnknownFieldsTypesAndUnsafeResults(): void
    {
        $catalog = new Catalog();
        foreach ([
            ['sound', ['clip' => 'https://invalid.local/x']],
            ['message', ['position' => 'center']],
            ['message', ['text' => 'Hi', 'position' => null]],
            ['message', ['text' => 'Hi', 'position' => [10, 20]]],
            ['message', ['text' => 'Hi', 'position' => 'cursor']],
            ['reaction', ['symbol' => 'star', 'motion' => 'avalanche', 'position' => 'left']],
            ['reaction', ['symbol' => 'star', 'motion' => 'spin']],
            ['sound', ['clip' => 'bell', 'position' => 'right']],
            ['message', ['text' => "test\u{202E}"]],
            ['message', ['text' => "\u{00A0}"]],
            ['message', ['text' => "\u{200B}\u{2060}"]],
            ['message', ['text' => "\u{E0061}"]],
            ['message', ['text' => "\u{F0000}"]],
            ['message', ['text' => "\u{E0100}\u{0307}"]],
            ['message', ['text' => "\tTabbed"]],
            ['message', ['text' => "a\u{061C}b"]],
            ['typing', ['phrase' => 'hello', 'command' => 'invalid']],
            ['quiz', ['question' => 'A', 'options' => ['a', 'b'], 'answer' => 3]],
            ['choice', ['question' => '?', 'options' => ['x', 'x']]],
            ['unregistered', []],
        ] as [$kind, $config]) {
            try {
                $catalog->validate(new Input(['kind' => $kind, 'duration' => $kind === 'sound' ? 5 : 10, 'config' => $config]));
                self::fail('Invalid module accepted');
            } catch (Fault $e) {
                self::assertSame(422, $e->status);
            }
        }
        $this->expectException(Fault::class);
        $catalog->result('typing', ['phrase' => 'OK'], new Input(['keys' => 'private']));
    }
}
