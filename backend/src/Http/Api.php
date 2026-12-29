<?php
declare(strict_types=1);

namespace YoursRemotely\Http;

use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Services;
use YoursRemotely\Support\{Fault, Input, Json};
use Symfony\Component\EventDispatcher\EventDispatcher;
use Symfony\Component\HttpFoundation\{Cookie, JsonResponse, Request, RequestStack, Response};
use Symfony\Component\HttpKernel\Controller\ControllerResolver;
use Symfony\Component\HttpKernel\EventListener\RouterListener;
use Symfony\Component\HttpKernel\Exception\HttpExceptionInterface;
use Symfony\Component\HttpKernel\HttpKernel;
use Symfony\Component\Routing\Matcher\UrlMatcher;
use Symfony\Component\Routing\{RequestContext, Route, RouteCollection};

final readonly class Api
{
    private RouteCollection $routes;

    public function __construct(private Services $app)
    {
        $this->routes = new RouteCollection();
        $this->register();
    }

    private function register(): void
    {
        $s = $this->app;
        $account = $s->accounts;
        $this->route('GET', '/health', '', function () use ($s) {
            Fault::require($s->db->value('SELECT 1') === 1 && (string) $s->redis->ping() === 'PONG', 'unavailable', 503);
            return ['version' => 1, 'status' => 'ready'];
        });
        $this->route('GET', '/auth/session', '', function ($a, $b, $id, $ip, Request $request) use ($account, $s) {
            try {
                $actor = $this->actor($request)->require('member');
                // Read the revision first. A concurrent change will force a refresh on the first heartbeat.
                $revision = $s->state->snapshot($actor, '')['revision'];
                return ['member' => $account->profile($actor), 'revision' => $revision];
            } catch (Fault $error) {
                if ($error->status !== 401) throw $error;
                return ['member' => null];
            }
        });
        $this->route('POST', '/auth/register', '', fn ($a, $b, $id, $ip) => $this->session($account->register($b, $ip), 201));
        $this->route('POST', '/auth/login', '', fn ($a, $b, $id, $ip) => $this->session($account->login($b, $ip)));
        $this->route('POST', '/auth/logout', 'member', fn ($a) => $this->forget($account->revokeSession($a, $a->id)));
        $this->route('POST', '/auth/logout-all', 'member device', fn ($a, $b) => $this->forget($account->logoutAll($a, $b)));
        $this->route('POST', '/auth/recover', '', fn ($a, $b, $id, $ip) => $s->codes->recover($b, $ip));
        $this->route('POST', '/auth/reset', '', fn ($a, $b, $id, $ip) => $account->resetPassword($b, $ip));
        $this->route('GET', '/me/email', 'member device', fn ($a) => $s->codes->status($a));
        $this->route('POST', '/me/email', 'member device', fn ($a, $b, $id, $ip) => $account->requestEmail($a, $b, $ip));
        $this->route('POST', '/me/email/verify', 'member device', fn ($a, $b) => $s->codes->verify($a, $b));
        $this->route('GET', '/me', 'member desktop', fn ($a) => $account->profile($a));
        $this->route('PATCH', '/me', 'member', fn ($a, $b) => $account->update($a, $b));
        $this->route('PATCH', '/me/password', 'member', fn ($a, $b) => $this->forget($account->changePassword($a, $b)));
        $this->route('DELETE', '/me', 'member', fn ($a, $b) => $this->forget($account->delete($a, $b)));
        $this->route('DELETE', '/sessions/{id}', 'member desktop', fn ($a, $b, $id) => $account->revokeSession($a, $id));
        $this->route('POST', '/devices/register', '', fn ($a, $b, $id, $ip) => $account->register($b, $ip, desktop: true), 201);
        $this->route('POST', '/devices/enroll', '', fn ($a, $b, $id, $ip) => $account->enroll($b, $ip), 201);
        $this->route('PATCH', '/devices/{id}', 'member desktop device', fn ($a, $b, $id) => $account->device($a, $id, $b));
        $this->route('DELETE', '/devices/{id}', 'member desktop device', fn ($a, $b, $id) => $account->device($a, $id, null));
        $this->route('POST', '/safety', 'member device', fn ($a, $b) => $account->safety($a, $b));
        $this->route('PATCH', '/availability', 'device', fn ($a, $b) => $account->availability($a, $b));
        $this->route('GET', '/presets', 'member desktop', fn ($a) => $s->presets->list($a));
        $this->route('POST', '/presets', 'member desktop', fn ($a, $b) => $s->presets->save($a, $b), 201);
        $this->route('PUT', '/presets/{id}', 'member desktop', fn ($a, $b, $id) => $s->presets->save($a, $b, $id));
        $this->route('DELETE', '/presets/{id}', 'member desktop', fn ($a, $b, $id) => $s->presets->delete($a, $id));
        $this->route('POST', '/requests/{id}/report', 'member desktop', fn ($a, $b, $id) => $s->requests->report($a, $id, $b));
        $this->route('GET', '/connections', 'member desktop', fn ($a) => $s->connections->list($a));
        $this->route('POST', '/connections', 'member desktop', fn ($a, $b) => $s->connections->invite($a, $b), 201);
        $this->route('PATCH', '/connections/{id}', 'member desktop', fn ($a, $b, $id) => $s->connections->respond($a, $id, $b));
        $this->route('DELETE', '/connections/{id}', 'member desktop', fn ($a, $b, $id) => $s->connections->respond($a, $id, null));
        $this->route('PUT', '/connections/{id}/permission', 'member desktop', fn ($a, $b, $id) => $s->connections->grant($a, $id, $b));
        $this->route('DELETE', '/permissions/{id}', 'member desktop', fn ($a, $b, $id) => $s->connections->revoke($a, $id));
        $this->route('POST', '/blocks', 'member desktop', fn ($a, $b) => $s->connections->block($a, $b), 201);
        $this->route('DELETE', '/blocks/{id}', 'member desktop', fn ($a, $b, $id) => $s->connections->unblock($a, $id));
        $this->route('POST', '/groups', 'member', fn ($a, $b) => $s->groups->save($a, $b), 201);
        $this->route('PUT', '/groups/{id}', 'member', fn ($a, $b, $id) => $s->groups->save($a, $b, $id));
        $this->route('DELETE', '/groups/{id}', 'member', fn ($a, $b, $id) => $s->groups->delete($a, $id));
        $this->route('POST', '/groups/{id}/requests', 'member', fn ($a, $b, $id) => $s->groups->send($a, $id, $b), 201);
        $this->route('GET', '/shared-groups', 'member desktop', fn ($a) => $s->shared->list($a));
        $this->route('POST', '/shared-groups', 'member desktop', fn ($a, $b) => $s->shared->create($a, $b), 201);
        $this->route('PATCH', '/shared-groups/{id}', 'member desktop', fn ($a, $b, $id) => $s->shared->manage($a, $id, $b));
        $this->route('DELETE', '/shared-groups/{id}', 'member desktop', fn ($a, $b, $id) => $s->shared->delete($a, $id));
        $this->route('PUT', '/shared-groups/{id}/permission', 'member desktop', fn ($a, $b, $id) => $s->shared->grant($a, $id, $b));
        $this->route('DELETE', '/group-permissions/{id}', 'member desktop', fn ($a, $b, $id) => $s->shared->revoke($a, $id));
        $this->route('GET', '/invitations', 'member desktop', fn ($a) => $s->invitations->list($a));
        $this->route('POST', '/invitations', 'member desktop', fn ($a, $b) => $s->invitations->create($a, $b), 201);
        $this->route('DELETE', '/invitations/{id}', 'member desktop', fn ($a, $b, $id) => $s->invitations->revoke($a, $id));
        $this->route('POST', '/invitations/preview', '', fn ($a, $b, $id, $ip) => $s->invitations->preview($b, $ip));
        $this->route('POST', '/invitations/handoff', '', fn ($a, $b, $id, $ip) => $s->handoffs->invitation($b, $ip), 201);
        $this->route('POST', '/guest/handoff', 'guest', fn ($a, $b, $id, $ip) => $s->handoffs->guest($a, $b, $ip), 201);
        $this->route('POST', '/handoffs/redeem', '', fn ($a, $b, $id, $ip) => self::timed($s->handoffs->redeem($b, $ip)));
        $this->route('POST', '/handoffs/accept', 'desktop', fn ($a, $b, $id, $ip) => $s->handoffs->accept($a, $b, $ip));
        $this->route('POST', '/invitations/accept', 'member desktop', fn ($a, $b, $id, $ip) => $s->invitations->accept($a, $b, $ip));
        $this->route('GET', '/links', 'member desktop', fn ($a, $b, $id, $ip, Request $r) =>
            $s->links->list($a, new Input($r->query->all())));
        $this->route('POST', '/links', 'member desktop', fn ($a, $b) => $s->links->create($a, $b), 201);
        $this->route('PATCH', '/links/{id}', 'member desktop', fn ($a, $b, $id) => $s->links->change($a, $id, $b));
        $this->route('DELETE', '/links/{id}', 'member desktop', fn ($a, $b, $id) => $s->links->change($a, $id, null));
        $this->route('GET', '/links/{id}/visits', 'member desktop', fn ($a, $b, $id, $ip, Request $r) =>
            $s->links->visits($a, $id, new Input($r->query->all())));
        $this->route('DELETE', '/guest-sessions/{id}', 'member desktop', fn ($a, $b, $id) => $s->links->endSession($a, $id));
        $this->route('POST', '/guest/access', '', fn ($a, $b, $id, $ip) => $s->links->exchange($b, $ip), 201);
        $this->route('GET', '/guest/session', 'guest', fn ($a) => $s->access->guestInfo($a) + ['requests' => $s->history->guest($a)]);
        $this->route('DELETE', '/guest/session', 'guest', fn ($a) => $s->links->endSession($a, $a->id));
        $this->route('POST', '/requests', 'member desktop guest', fn ($a, $b) => $s->requests->send($a, $b), 201);
        $this->route('POST', '/requests/{id}/cancel', 'member desktop device guest', fn ($a, $b, $id) => $s->requests->cancel($a, $id));
        $this->route('POST', '/requests/{id}/decision', 'device', fn ($a, $b, $id) => $s->requests->decision($a, $id, $b));
        $this->route('GET', '/flows', 'member', fn ($a) => $s->flows->list($a));
        $this->route('POST', '/flows', 'member', fn ($a, $b) => $s->flows->save($a, $b), 201);
        $this->route('POST', '/flows/validate', 'member', fn ($a, $b) => $s->flows->validate($a, $b));
        $this->route('GET', '/flows/{id}', 'member', fn ($a, $b, $id) => $s->flows->get($a, $id));
        $this->route('PUT', '/flows/{id}', 'member', fn ($a, $b, $id) => $s->flows->save($a, $b, $id));
        $this->route('DELETE', '/flows/{id}', 'member', fn ($a, $b, $id) => $s->flows->delete($a, $id));
        $this->route('POST', '/flows/{id}/run', 'member', fn ($a, $b, $id) => $s->flows->start($a, $id, $b), 201);
        $this->route('GET', '/flow-runs', 'member', fn ($a) => $s->flows->history($a));
        $this->route('GET', '/flow-runs/{id}', 'member', fn ($a, $b, $id) => $s->flows->details($a, $id));
        $this->route('POST', '/flow-runs/{id}/stop', 'member', fn ($a, $b, $id) => $s->flows->stop($a, $id));
        $this->route('GET', '/rewards', 'member', fn ($a) => $s->rewards->summary($a));
        $this->route('GET', '/rewards/transactions', 'member', fn ($a, $b, $id, $ip, Request $r) =>
            $s->rewards->history($a, new Input($r->query->all())));
        $this->route('POST', '/rewards', 'member', fn ($a, $b) => $s->rewards->save($a, $b), 201);
        $this->route('PUT', '/rewards/{id}', 'member', fn ($a, $b, $id) => $s->rewards->save($a, $b, $id));
        $this->route('DELETE', '/rewards/{id}', 'member', fn ($a, $b, $id) => $s->rewards->delete($a, $id));
        $this->route('POST', '/rewards/{id}/claim', 'member', fn ($a, $b, $id) => $s->rewards->claim($a, $id, $b));
        $this->route('POST', '/rewards/points', 'member', fn ($a, $b) => $s->rewards->manual($a, $b), 201);
        $this->route('GET', '/activity', 'member desktop', fn ($a) => $s->history->activity($a));
        $this->route('GET', '/activity/requests', 'member', fn ($a, $b, $id, $ip, Request $r) =>
            $s->history->requests($a, new Input($r->query->all())));
        $this->route('GET', '/activity/security', 'member', fn ($a, $b, $id, $ip, Request $r) =>
            $s->history->security($a, new Input($r->query->all())));
        $this->route('GET', '/activity/{id}', 'member', fn ($a, $b, $id) => $s->history->detail($a, $id));
        $this->route('POST', '/socket/ticket', 'member device guest', function (Principal $a, Input $body) use ($s) {
            $s->limits->take('socket', $a->id, 30);
            if ($a->kind === 'device') {
                $body->only('protocol');
                Fault::require(($body->data['protocol'] ?? null) === Auth::DEVICE_PROTOCOL, 'update_required', 409);
            } else {
                $body->only();
            }
            return self::timed($s->auth->ticket($a));
        });
    }

    /** A fresh one-time exchange supplies an independent clock sample before any socket frame. */
    private static function timed(array $receipt): array
    {
        return $receipt + ['serverTimeMs'=>(int) floor(microtime(true) * 1000)];
    }

    private function session(array $session, int $status = 200): JsonResponse
    {
        $response = new JsonResponse(['expiresAt' => $session['expires']], $status);
        $response->headers->setCookie(Cookie::create(Auth::COOKIE)
            ->withValue($session['token'])->withExpires($session['expires'])->withPath('/api/v1')
            ->withSecure(str_starts_with($this->app->config->origin, 'https://'))->withHttpOnly()->withSameSite('strict'));
        return $response;
    }

    private function forget(array $body): JsonResponse
    {
        $response = new JsonResponse($body);
        $response->headers->clearCookie(Auth::COOKIE, '/api/v1', secure: str_starts_with($this->app->config->origin, 'https://'), sameSite: 'strict');
        return $response;
    }

    private function actor(Request $request): Principal
    {
        if ($request->headers->has('Authorization')) {
            $authorization = (string) $request->headers->get('Authorization');
            Fault::require(str_starts_with($authorization, 'Bearer '), 'unauthorized', 401);
            return $this->app->auth->identify(substr($authorization, 7));
        }
        $actor = $this->app->auth->identify((string) $request->cookies->get(Auth::COOKIE, ''), true);
        // Bind a tab to the session it rendered. Another tab can replace the origin's cookie.
        $expected = $request->headers->get('X-Yours-Remotely-Session');
        Fault::require($expected === null || $expected === $actor->id, 'session_changed', 401);
        return $actor;
    }

    private function route(string $method, string $path, string $roles, callable $handler, int $status = 200): void
    {
        $noBody = ($method === 'DELETE' && $path !== '/me') || in_array($path, [
            '/auth/logout', '/requests/{id}/cancel', '/flow-runs/{id}/stop',
        ], true);
        $action = function (Request $request) use ($roles, $handler, $status, $noBody): JsonResponse {
            $actor = $roles === '' ? null : $this->actor($request)->require(...explode(' ', $roles));
            $body = new Input($request->isMethodSafe() ? [] : Json::object($request->getContent()));
            if ($noBody) $body->only();
            $ip = Limiter::source($request->getClientIp() ?? 'local');
            $result = $handler($actor, $body, $request->attributes->get('id'), $ip, $request);
            return $result instanceof JsonResponse ? $result : new JsonResponse($result, $status);
        };
        $this->routes->add($method.$path, new Route('/api/v1'.$path, ['_controller' => $action],
            ['id' => '[a-f0-9]{32}'], methods: [$method]));
    }

    public function handle(Request $request): Response
    {
        try {
            $origin = $request->headers->get('Origin');
            Fault::require($origin === null || $origin === $this->app->config->origin, 'origin_denied', 403);
            if (!$request->isMethodSafe()) {
                Fault::require($request->headers->get('X-Yours-Remotely-Client') === '1', 'client_required', 403);
                Fault::require($request->getContentTypeFormat() === 'json', 'json_required', 415);
                Fault::require((int) $request->headers->get('Content-Length') <= 65536 && strlen($request->getContent()) <= 65536, 'too_large', 413);
            }
            $stack = new RequestStack();
            $events = new EventDispatcher();
            $matcher = new UrlMatcher($this->routes, new RequestContext());
            $events->addSubscriber(new RouterListener($matcher, $stack, debug: false));
            $kernel = new HttpKernel($events, new ControllerResolver(), $stack);
            $response = $kernel->handle($request, catch: false);
        } catch (Fault $error) {
            $response = self::problem($error);
        } catch (HttpExceptionInterface $error) {
            $response = self::problem(new Fault('route_unavailable', $error->getStatusCode()));
        } catch (\Throwable $error) {
            return self::unexpected($error);
        }
        return self::protect($response);
    }

    private static function problem(Fault $error): JsonResponse
    {
        $headers = $error->retryAfter === null ? [] : ['Retry-After' => (string) $error->retryAfter];
        return new JsonResponse(['error' => $error->error, 'field' => $error->field], $error->status, $headers);
    }

    public static function unexpected(\Throwable $error): Response
    {
        // Do not log request data, SQL, stack arguments or exception messages.
        error_log('Service failure '.get_class($error).' in '.basename($error->getFile()).' line '.$error->getLine());
        return self::protect(self::problem(new Fault('unavailable', 503)));
    }

    private static function protect(Response $response): Response
    {
        $response->headers->set('Cache-Control', 'no-store, private');
        $response->headers->set('X-Content-Type-Options', 'nosniff');
        $response->headers->set('Referrer-Policy', 'no-referrer');
        $response->headers->set('Content-Security-Policy', "default-src 'none'; frame-ancestors 'none'");
        return $response;
    }
}
