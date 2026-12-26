<?php
declare(strict_types=1);

use Interaction\Services;
use Interaction\Support\{Config, Input, Secrets};

require dirname(__DIR__).'/vendor/autoload.php';

final class RollBackSample extends RuntimeException {}

ini_set('zend.exception_ignore_args', '1');
if (getenv('APP_ENV') !== 'test') throw new RuntimeException('Run only in APP_ENV=test.');
$s = new Services(Config::load());
$db = $s->db;
if ($db->value('SELECT COUNT(*) FROM users') !== 0) throw new RuntimeException('Use an empty test database.');

/** Keep the same account, process and measured code path at both history sizes. */
function measure(callable $snapshot, string $label): void
{
    $times = [];
    for ($i = 0; $i < 33; ++$i) {
        $start = hrtime(true);
        $snapshot();
        if ($i >= 3) $times[] = (hrtime(true) - $start) / 1e6;
    }
    sort($times);
    printf("%s: p50 %.2f ms, p95 %.2f ms, n=30\n", $label, $times[14], $times[28]);
}

try {
    $db->transaction(function () use ($db, $s) {
        $ip = '2001:db8::'.bin2hex(random_bytes(2)).':'.bin2hex(random_bytes(2));
        $login = ['handle' => 'sample_'.bin2hex(random_bytes(6)), 'password' => Secrets::token('p')];
        $session = $s->accounts->register(new Input($login + ['displayName' => 'Sample']), $ip);
        $actor = $s->auth->identify($session['token'], true);
        $enrollment = $s->accounts->enroll(new Input($login + ['label' => 'Test', 'permissions' => ['message']]), $ip);
        $device = $s->auth->identify($enrollment['token']);
        $generation = $s->state->connect($device);
        $member = fn () => $s->state->snapshot($actor, '');
        $desktop = fn () => $s->state->snapshot($device, $generation);
        measure($member, 'Member with empty history');
        measure($desktop, 'Device with empty history');
        $now = time();
        for ($batch = 0; $batch < 25; ++$batch) {
            $params = [];
            for ($n = 0; $n < 200; ++$n) {
                $time = $now - ($batch * 200 + $n + 1) * 60;
                array_push($params, Secrets::id(), $actor->owner, $device->id, $generation, Secrets::id(),
                    Secrets::digest(Secrets::id()), $time + 10, $time + 60, $time, $time + 5);
            }
            $db->execute('INSERT INTO interactions (id, owner_id, device_id, generation, grant_id, request_key,
                kind, randomized, duration, status, deadline, authorized_until, created_at, updated_at) VALUES '.
                implode(',', array_fill(0, 200, "(?,?,?,?,?,?,'message',0,5,'completed',?,?,?,?)")), $params);
        }
        foreach (['requested', 'accepted', 'executing', 'completed'] as $status) {
            $db->execute('INSERT INTO transitions(interaction_id, status, occurred_at)
                SELECT id, ?, updated_at FROM interactions WHERE owner_id = ?', [$status, $actor->owner]);
        }
        measure($member, 'Member with 5,000 interactions and 20,000 transitions');
        measure($desktop, 'Device with 5,000 interactions and 20,000 transitions');
        $db->execute("INSERT INTO audit (owner_id, event, subject_id, context, occurred_at)
            SELECT owner_id, 'session_revoked', id, JSON_OBJECT(), created_at FROM interactions WHERE owner_id = ?",
            [$actor->owner]);
        $before = $now - 4500 * 60;
        $requests = new Input(['before' => $before.'.'.str_repeat('0', 32)]);
        $security = new Input(['before' => $before.'.1']);
        measure(fn () => $s->history->requests($actor, new Input([])), 'First page of 5,000 requests');
        measure(fn () => $s->history->requests($actor, $requests), 'Requests after 4,500 entries');
        measure(fn () => $s->history->security($actor, $security), 'Audit after 4,500 entries');
        // Reuse the synthetic rows as distinct visits and expired links, still inside the rollback.
        $db->execute("INSERT INTO open_links (id, owner_id, device_id, label, digest, permissions,
                single_use, max_requests, max_concurrent, max_guests, created_at, expires_at)
            SELECT id, owner_id, device_id, 'Sample', request_key, JSON_ARRAY('message'),
                0, 1, 1, 1, created_at, deadline FROM interactions WHERE owner_id = ?", [$actor->owner]);
        $db->execute('INSERT INTO guests (id, link_id, digest, created_at, expires_at)
            SELECT id, id, digest, created_at, expires_at FROM open_links WHERE owner_id = ?', [$actor->owner]);
        measure($member, 'Member with archived requests and 5,000 expired guest links');
        measure($desktop, 'Device with archived requests and 5,000 expired guest links');
        $current = new Input(['view' => 'current']);
        $older = new Input(['view' => 'all'] + $requests->data);
        measure(fn () => $s->links->list($actor, $current), 'Current links with 5,000 archived');
        measure(fn () => $s->links->list($actor, $older), 'Links after 4,500 entries');
        $link = $db->value('SELECT id FROM open_links WHERE owner_id = ? ORDER BY created_at LIMIT 1', [$actor->owner]);
        $db->execute('UPDATE guests g JOIN open_links l ON l.id = g.link_id SET g.link_id = ? WHERE l.owner_id = ?',
            [$link, $actor->owner]);
        measure(fn () => $s->links->visits($actor, $link, $current), 'Current visits with 5,000 ended');
        measure(fn () => $s->links->visits($actor, $link, $older), 'Visits after 4,500 entries');
        throw new RollBackSample();
    });
} catch (RollBackSample) {
    if ($db->value('SELECT COUNT(*) FROM users') !== 0) throw new RuntimeException('Unexpected data after rollback');
    echo "Sample data rolled back.\n";
}
