<?php
declare(strict_types=1);

namespace YoursRemotely\Tests;

use Opis\JsonSchema\Validator;
use PHPUnit\Framework\Assert;
use Symfony\Component\HttpFoundation\{Request, Response};

/** Exercise the same OpenAPI shapes that consumers see. No example payload or credential is logged. */
final class HttpContract
{
    private const BASE = 'https://yours-remotely.example.invalid/v1';
    private static ?object $spec = null;
    private static ?Validator $validator = null;
    private static array $verified = [];

    public static function beginCoverage(): void
    {
        self::$verified = [];
    }

    public static function covered(): array
    {
        return array_keys(self::$verified);
    }

    public static function document(): object
    {
        return self::$spec ??= json_decode(file_get_contents(dirname(__DIR__, 2).'/contracts/openapi.v1.json'),
            false, 128, JSON_THROW_ON_ERROR);
    }

    private static function validator(): Validator
    {
        if (self::$validator === null) {
            self::$validator = new Validator();
            // The schema library resolves local references from a JSON Schema document.
            // Keep OpenAPI's component names, mapping only the root JSON Pointer.
            $encoded = json_encode(self::document()->components->schemas, JSON_THROW_ON_ERROR | JSON_UNESCAPED_SLASHES);
            $definitions = json_decode(str_replace('#/components/schemas/', '#/$defs/', $encoded), false, 128, JSON_THROW_ON_ERROR);
            self::$validator->resolver()->registerRaw((object) [
                '$schema' => 'https://json-schema.org/draft/2020-12/schema', '$defs' => $definitions,
            ], self::BASE);
        }
        return self::$validator;
    }

    public static function shape(string $name, mixed $data, string $where, bool $valid = true): void
    {
        $result = self::validator()->validate($data, self::BASE.'#/$defs/'.$name);
        $error = $result->error();
        while ($error && $error->subErrors()) $error = $error->subErrors()[0];
        $field = $error ? implode('/', $error->data()->fullPath()) : '';
        $detail = $error ? ' '.$error->keyword().' at '.$field : '';
        Assert::assertSame($valid, $result->isValid(), "$where $name$detail");
    }

    private static function schema(object $message): string
    {
        $ref = $message->content->{'application/json'}->schema->{'$ref'};
        return substr($ref, strlen('#/components/schemas/'));
    }

    public static function check(Request $request, Response $response): void
    {
        $data = json_decode($response->getContent(), false, 128, JSON_THROW_ON_ERROR);
        if (!$response->isSuccessful()) {
            self::shape('Problem', $data, 'HTTP error');
            return;
        }
        $path = substr($request->getPathInfo(), strlen('/api/v1'));
        $path = preg_replace('~/[a-f0-9]{32}(?=/|$)~D', '/{id}', $path);
        $method = strtolower($request->getMethod());
        $operation = self::document()->paths->{$path}->{$method} ?? null;
        Assert::assertNotNull($operation, 'Undocumented operation');
        $description = "$method $path";
        if (isset($operation->requestBody)) {
            self::shape(self::schema($operation->requestBody),
                json_decode($request->getContent(), false, 128, JSON_THROW_ON_ERROR), $description.' request');
        }
        $message = $operation->responses->{(string) $response->getStatusCode()} ?? null;
        Assert::assertNotNull($message, "$description unexpected success status");
        self::shape(self::schema($message), $data, $description.' response');
        self::$verified[$operation->operationId] = true;
    }
}
