<?php
declare(strict_types=1);

namespace YoursRemotely\Security;

use YoursRemotely\Delivery\{Catalog, Lifecycle};
use YoursRemotely\Sharing\SharedGroups;
use YoursRemotely\Support\{Database, Fault, Input, Json, Secrets};

final readonly class Accounts
{
    private const MAX_SESSIONS = 24;

    public function __construct(
        private Database $db,
        private Auth $auth,
        private Limiter $limiter,
        private Catalog $catalog,
        private Lifecycle $life,
        private AccountCodes $codes,
        private SharedGroups $groups,
    ) {}

    private function handle(Input $input): string
    {
        return strtolower($input->pattern('handle', '/^[a-zA-Z0-9_]{3,32}$/D'));
    }

    public function register(Input $input, string $ip, bool $desktop = false): array
    {
        $this->limiter->take('register', $ip, 8, 600);
        $input->only('handle', 'displayName', 'locale', 'password', 'email', ...($desktop ? ['label'] : []));
        $email = array_key_exists('email', $input->data) ? $this->codes->address($input, $ip, 'verify') : null;
        $handle = $this->handle($input);
        $display = $desktop && !array_key_exists('displayName', $input->data) ? $handle : $input->string('displayName', 1, 60);
        $locale = $input->enum('locale', ['en', 'pl'], 'en');
        $label = $desktop ? $input->string('label', 1, 60) : null;
        $password = Secrets::password($input->string('password', 12, 128, false));
        $owner = Secrets::id();
        return $this->db->transaction(function () use ($owner, $handle, $display, $locale, $password, $label, $email) {
            $this->db->execute(
                'INSERT INTO users (id, handle, display_name, locale, password_hash, created_at) VALUES (?,?,?,?,?,?)',
                [$owner, $handle, $display, $locale, $password, time()]
            );
            $this->db->execute('INSERT INTO activity_versions (owner_id) VALUES (?)', [$owner]);
            $this->db->audit($owner, 'registered');
            if ($email !== null) $this->codes->queue($owner, $email, 'verify');
            return $label === null ? $this->session($owner, 'Browser') : $this->issueDevice($owner, $label);
        });
    }

    /** @return array{id:string,password_hash:string} */
    private function verify(Input $input, string $ip): array
    {
        $handle = $this->handle($input);
        $password = $input->string('password', 1, 128, false);
        $this->limiter->take('login-ip', $ip, 30, 300);
        $this->limiter->takeForTarget('login-handle', $handle, $ip, 10, 100, 300);
        $user = $this->db->one('SELECT id, password_hash FROM users WHERE handle = ?', [$handle]);
        // Do equivalent password work on a miss to avoid a fast username oracle.
        $valid = $user ? password_verify($password, $user['password_hash']) : (bool) Secrets::password($password);
        Fault::require($user && $valid, 'invalid_credentials', 401);
        return $user;
    }

    /** Argon2 runs outside the lock. A concurrent password change invalidates that proof. */
    private function lockVerified(#[\SensitiveParameter] array $user): string
    {
        $owner = $user['id'];
        $this->db->lockUsers($owner);
        $current = $this->db->value('SELECT password_hash FROM users WHERE id = ?', [$owner]);
        Fault::require(is_string($current) && hash_equals($current, $user['password_hash']), 'invalid_credentials', 401);
        return $owner;
    }

    public function login(Input $input, string $ip): array
    {
        $input->only('handle', 'password', 'label');
        $user = $this->verify($input, $ip);
        $label = array_key_exists('label', $input->data) ? $input->string('label', 1, 60) : 'Browser';
        return $this->db->transaction(function () use ($user, $label) {
            return $this->session($this->lockVerified($user), $label);
        });
    }

    /** Returned secret goes only to the HttpOnly Set-Cookie header. */
    private function session(string $owner, string $label): array
    {
        $now = time();
        $this->db->execute('DELETE FROM sessions WHERE user_id = ? AND expires_at <= ?', [$owner, $now]);
        $count = $this->db->value('SELECT COUNT(*) FROM sessions WHERE user_id = ?', [$owner]);
        if ($count >= self::MAX_SESSIONS) {
            foreach ($this->db->all('SELECT id FROM sessions WHERE user_id = ? ORDER BY created_at, id LIMIT ?',
                [$owner, $count - self::MAX_SESSIONS + 1]) as $retired) {
                $this->life->stopSender('member', $retired['id']);
            }
            $removed = $this->db->execute(
                'DELETE FROM sessions WHERE user_id = ? ORDER BY created_at, id LIMIT ?',
                [$owner, $count - self::MAX_SESSIONS + 1]
            );
            $this->db->audit($owner, 'session_limit', context: ['ended' => $removed]);
        }
        $id = Secrets::id();
        $token = Secrets::token('w');
        $expires = $now + 7 * 86400;
        $this->db->execute(
            'INSERT INTO sessions (id, user_id, digest, label, expires_at, created_at) VALUES (?,?,?,?,?,?)',
            [$id, $owner, Secrets::digest($token), $label, $expires, $now]
        );
        $this->db->audit($owner, 'signed_in', $id);
        return compact('token', 'expires');
    }

    public function enroll(Input $input, string $ip): array
    {
        $input->only('handle', 'password', 'label');
        $user = $this->verify($input, $ip);
        $label = $input->string('label', 1, 60);
        return $this->db->transaction(function () use ($user, $label) {
            return $this->issueDevice($this->lockVerified($user), $label);
        });
    }

    /** Caller holds the owner lock. Only current computers are selectable. */
    private function deviceLabels(string $owner, ?string $except = null): array
    {
        $rows = $this->db->all('SELECT id, label FROM devices WHERE owner_id = ? AND expires_at > ?', [$owner, time()]);
        $labels = [];
        foreach ($rows as $row) {
            if ($row['id'] !== $except) $labels[] = mb_convert_case($row['label'], MB_CASE_FOLD);
        }
        return $labels;
    }

    private function issueDevice(string $owner, string $label): array
    {
        // Authentication never grants even a single interaction type.
        $permissions = [];
        $labels = $this->deviceLabels($owner);
        Fault::require(count($labels) < 20, 'device_limit', 409);
        // Distinguish default names without exposing the OS host or asking at login.
        $base = $label;
        for ($number = 2; in_array(mb_convert_case($label, MB_CASE_FOLD), $labels, true); $number++) {
            $suffix = " ($number)";
            $label = mb_substr($base, 0, 60 - strlen($suffix)).$suffix;
        }
        $id = Secrets::id();
        $token = Secrets::token('d');
        $expires = time() + 90 * 86400;
        $this->db->execute(
            'INSERT INTO devices (id, owner_id, label, digest, permissions, created_at, expires_at) VALUES (?,?,?,?,?,?,?)',
            [$id, $owner, $label, Secrets::digest($token), Json::encode($permissions), time(), $expires]
        );
        $this->db->execute('INSERT INTO device_controls (device_id) VALUES (?)', [$id]);
        $this->db->audit($owner, 'device_enrolled', $id);
        $accountToken = Secrets::token('a');
        $this->db->execute('INSERT INTO desktop_accounts (device_id, digest) VALUES (?,?)', [$id, Secrets::digest($accountToken)]);
        return compact('id', 'label', 'token', 'accountToken', 'expires', 'permissions');
    }

    public function profile(Principal $actor): array
    {
        $user = $this->db->one(
            'SELECT id, handle, display_name displayName, locale, paused, links_suspended, rewards_enabled,
                COALESCE(v.revision, 0) safety_revision
                FROM users LEFT JOIN safety_versions v ON v.owner_id = users.id WHERE users.id = ?',
            [$actor->owner]
        ) ?? throw new Fault('unauthorized', 401);
        $devices = $this->db->all(
            'SELECT id, label, permissions, created_at createdAt, last_seen lastSeen, expires_at expiresAt, live_until,
                c.availability, c.stopped, c.links_blocked linksBlocked
             FROM devices d JOIN device_controls c ON c.device_id = d.id
             WHERE owner_id = ? ORDER BY created_at DESC, id', [$actor->owner]
        );
        foreach ($devices as &$device) {
            $device['permissions'] = Json::decode($device['permissions']);
            $device['online'] = $device['live_until'] > time() && $device['expiresAt'] > time() && $device['availability'] !== 'offline';
            $device['stopped'] = (bool) $device['stopped'];
            $device['linksBlocked'] = (bool) $device['linksBlocked'];
            if (!$device['online']) $device['availability'] = 'offline';
            unset($device['live_until']);
        }
        $sessions = $this->db->all(
            'SELECT id, label, created_at createdAt, expires_at expiresAt FROM sessions
             WHERE user_id = ? AND expires_at > ? ORDER BY created_at DESC, id', [$actor->owner, time()]
        );
        return [
            'id' => $user['id'], 'handle' => $user['handle'], 'displayName' => $user['displayName'],
            'locale' => $user['locale'], 'paused' => (bool) $user['paused'], 'linksSuspended' => (bool) $user['links_suspended'],
            'safetyRevision' => (int) $user['safety_revision'], 'rewardsEnabled' => (bool) $user['rewards_enabled'],
            'devices' => $devices, 'sessions' => $sessions, 'sessionId' => $actor->id,
        ];
    }

    public function update(Principal $actor, Input $input): array
    {
        $rewards = array_key_exists('rewardsEnabled', $input->data) ? $input->flag('rewardsEnabled') : null;
        $input->only('displayName', 'locale', 'rewardsEnabled', ...($rewards ? ['safetyRevision'] : []));
        $name = $input->string('displayName', 1, 60);
        $locale = $input->enum('locale', ['en', 'pl']);
        $expected = $rewards ? $input->integer('safetyRevision', 0, PHP_INT_MAX) : null;
        return $this->db->transaction(function () use ($actor, $name, $locale, $rewards, $expected) {
            $this->db->lockUsers($actor->owner);
            $this->auth->current($actor);
            $this->db->execute('UPDATE users SET display_name = ?, locale = ? WHERE id = ?', [$name, $locale, $actor->owner]);
            if ($rewards !== null) {
                $this->life->advanceSafety($actor->owner, $expected);
                $changed = $this->db->execute('UPDATE users SET rewards_enabled = ? WHERE id = ?', [$rewards, $actor->owner]);
                if ($changed && !$rewards) {
                    $this->life->disableRewards($actor->owner);
                    $this->narrowGrants($actor->owner, ['points']);
                }
                $this->db->audit($actor->owner, $rewards ? 'rewards_enabled' : 'rewards_disabled');
            }
            $this->db->audit($actor->owner, 'profile_updated');
            return $this->profile($actor);
        });
    }

    public function revokeSession(Principal $actor, string $id): array
    {
        return $this->db->transaction(function () use ($actor, $id) {
            $this->db->lockUsers($actor->owner);
            $this->auth->current($actor);
            $count = $this->db->execute('DELETE FROM sessions WHERE id = ? AND user_id = ?', [$id, $actor->owner]);
            Fault::require($count === 1, 'not_found', 404);
            $this->life->stopSender('member', $id);
            $this->db->audit($actor->owner, 'session_revoked', $id);
            return ['id' => $id];
        });
    }

    public function device(Principal $actor, string $id, ?Input $settings): array
    {
        return $this->db->transaction(function () use ($actor, $id, $settings) {
            $this->db->lockUsers($actor->owner);
            $this->auth->current($actor);
            Fault::require($actor->kind !== 'device' || $actor->id === $id, 'forbidden', 403);
            $device = $this->db->one('SELECT id, label, permissions, expires_at FROM devices WHERE id = ? AND owner_id = ?', [$id, $actor->owner]);
            Fault::require((bool) $device, 'not_found', 404);
            $event = $settings ? 'device_updated' : 'device_revoked';
            if ($settings) {
                Fault::require($device['expires_at'] > time(), 'permission_expired', 410);
                $existing = Json::decode($device['permissions']);
                $permissions = $this->catalog->permissions($settings, true);
                if ($actor->kind !== 'device') {
                    $settings->only('label', 'permissions');
                    $label = $settings->string('label', 1, 60);
                    Fault::require(!array_diff($permissions, $existing), 'desktop_required', 403);
                    if ($label !== $device['label']) {
                        Fault::require(!in_array(mb_convert_case($label, MB_CASE_FOLD), $this->deviceLabels($actor->owner, $id), true),
                            'device_name_taken', 409);
                    }
                } else {
                    $settings->only('permissions', 'previousPermissions');
                    $label = $device['label'];
                    $expected = $settings->strings('previousPermissions', 0, 64, 32);
                    Fault::require($expected === $existing, 'device_changed', 409);
                }
                if ($permissions !== $existing) {
                    $this->life->advanceSafety($actor->owner);
                    $this->life->stop('device_id = ?', [$id], $event);
                    $this->narrowGrants($actor->owner, array_diff($existing, $permissions), $id);
                }
                $this->db->execute('UPDATE devices SET label = ?, permissions = ? WHERE id = ?', [$label, Json::encode($permissions), $id]);
            } else {
                $this->life->advanceSafety($actor->owner);
                $this->life->stop('device_id = ?', [$id], $event);
                $this->life->stopSender('desktop', $id);
                $this->db->execute('DELETE FROM devices WHERE id = ?', [$id]);
            }
            $this->db->audit($actor->owner, $event, $id);
            return ['id' => $id];
        });
    }

    /** Withdrawal is durable. Re-enabling a kind later never broadens an old URL or friend grant. */
    private function narrowGrants(string $owner, array $removed, ?string $deviceId = null): void
    {
        if (!$removed) return;
        $now = time();
        foreach (['permissions', 'group_grants', 'open_links'] as $table) {
            $links = $table === 'open_links';
            $rows = $this->db->all(
                "SELECT id, permissions FROM $table WHERE owner_id = ? AND (expires_at IS NULL OR expires_at > ?)
                  AND (? IS NULL OR device_id = ?)".($links ? ' AND revoked_at IS NULL' : ''),
                [$owner, $now, $deviceId, $deviceId]
            );
            foreach ($rows as $row) {
                $scope = Json::decode($row['permissions']);
                if (!array_intersect($scope, $removed)) continue;
                $remaining = $this->catalog->effective(array_diff($scope, $removed), $scope, true);
                $id = $row['id'];
                if ($links) {
                    $this->life->narrowLink($owner, $id, $remaining);
                } elseif ($remaining) {
                    $this->db->execute("UPDATE $table SET permissions = ? WHERE id = ?", [Json::encode($remaining), $id]);
                    $this->db->audit($owner, 'permission_narrowed', $id);
                } else {
                    $this->life->stop('grant_id = ?', [$id], 'permission_revoked');
                    $this->db->execute("DELETE FROM $table WHERE id = ?", [$id]);
                    $this->db->audit($owner, 'permission_revoked', $id);
                }
            }
        }
    }

    /** A receiver may only change its own availability. Restricting access always takes precedence. */
    public function availability(Principal $actor, Input $input): array
    {
        $actor->require('device');
        $value = $input->enum('availability', ['online', 'away', 'dnd', 'offline']);
        $block = in_array($value, ['dnd', 'offline'], true);
        $input->only('availability', ...($block ? [] : ['safetyRevision']));
        $expected = $block ? null : $input->integer('safetyRevision', 0, PHP_INT_MAX);
        return $this->db->transaction(function () use ($actor, $value, $block, $expected) {
            $this->db->lockUsers($actor->owner);
            $this->auth->current($actor);
            $revision = $this->life->advanceSafety($actor->owner, $expected);
            $this->db->execute('UPDATE device_controls SET availability = ? WHERE device_id = ?', [$value, $actor->id]);
            if ($block) $this->life->stop('device_id = ?', [$actor->id], 'device_unavailable');
            $this->db->changed($actor->owner);
            return ['availability'=>$value, 'safetyRevision'=>$revision];
        });
    }

    public function safety(Principal $actor, Input $input): array
    {
        $action = $input->enum('action', ['pause', 'resume', 'suspend_links', 'enable_links', 'emergency_stop']);
        $relaxes = in_array($action, ['resume', 'enable_links'], true);
        $input->only('action', ...($relaxes ? ['safetyRevision'] : []));
        $expected = $relaxes ? $input->integer('safetyRevision', 0, PHP_INT_MAX) : null;
        return $this->db->transaction(function () use ($actor, $action, $expected) {
            $owner = $actor->owner;
            $this->db->lockUsers($owner);
            $this->auth->current($actor);
            // A resume issued before a later stop must not undo the stop, even if requests arrive out of order.
            $revision = $this->life->advanceSafety($owner, $expected);
            $pause = in_array($action, ['pause', 'emergency_stop'], true);
            $suspend = in_array($action, ['suspend_links', 'emergency_stop'], true);
            if ($action === 'emergency_stop') {
                // Account changes cannot release a receiver's emergency stop, even if it was offline.
                $this->db->execute('UPDATE device_controls c JOIN devices d ON d.id = c.device_id
                    SET c.stopped = 1, c.links_blocked = 1 WHERE d.owner_id = ?', [$owner]);
            } elseif ($actor->kind === 'device' && $action === 'resume') {
                $this->db->execute('UPDATE device_controls SET stopped = 0 WHERE device_id = ?', [$actor->id]);
            } elseif ($actor->kind === 'device' && $action === 'enable_links') {
                $this->db->execute('UPDATE device_controls SET links_blocked = 0 WHERE device_id = ?', [$actor->id]);
            }
            if ($pause || $action === 'resume') {
                $this->db->execute('UPDATE users SET paused = ? WHERE id = ?', [$pause, $owner]);
            }
            if ($suspend || $action === 'enable_links') {
                $this->db->execute('UPDATE users SET links_suspended = ? WHERE id = ?', [$suspend, $owner]);
            }
            if ($pause) {
                $this->life->stop('owner_id = ? OR sender_id = ?', [$owner, $owner], $action);
            }
            if ($pause || $suspend) {
                $this->life->endLinks($owner, $action);
            }
            $this->db->audit($owner, $action, $actor->id);
            $row = $this->db->one('SELECT paused, links_suspended FROM users WHERE id = ?', [$owner]);
            return ['paused' => (bool) $row['paused'], 'linksSuspended' => (bool) $row['links_suspended'],
                'safetyRevision' => $revision];
        });
    }

    /** @return array{id:string,password_hash:string} */
    private function confirmPassword(Principal $actor, #[\SensitiveParameter] string $password): array
    {
        $this->limiter->take('password-proof', $actor->owner, 5, 600);
        $user = $this->db->one('SELECT id, password_hash FROM users WHERE id = ?', [$actor->owner]);
        Fault::require($user && password_verify($password, $user['password_hash']), 'invalid_credentials', 403);
        return $user;
    }

    public function changePassword(Principal $actor, Input $input): array
    {
        $keep = $input->flag('keepDesktops', false);
        $input->only('password', 'newPassword', 'keepDesktops', ...($keep ? ['expectedDeviceIds'] : []));
        $reviewed = $keep ? $input->strings('expectedDeviceIds', 0, 20, 32) : [];
        foreach ($reviewed as $id) {
            Fault::require((bool) preg_match('/^[0-9a-f]{32}$/D', $id), field: 'expectedDeviceIds');
        }
        sort($reviewed, SORT_STRING);
        $password = $input->string('password', 1, 128, false);
        $next = $input->string('newPassword', 12, 128, false);
        Fault::require($next !== $password, 'same_password');
        $user = $this->confirmPassword($actor, $password);
        $hash = Secrets::password($next);
        return $this->db->transaction(function () use ($actor, $user, $hash, $keep, $reviewed) {
            $owner = $this->lockVerified($user);
            $this->auth->current($actor);
            if ($keep) {
                // Enrollment takes the same lock. Never retain a computer added after the review.
                $current = $this->db->all('SELECT id FROM devices WHERE owner_id = ? AND expires_at > ? ORDER BY id',
                    [$owner, time()]);
                Fault::require(array_column($current, 'id') === $reviewed, 'devices_changed', 409);
            }
            $this->db->execute('UPDATE users SET password_hash = ? WHERE id = ?', [$hash, $owner]);
            if ($keep) {
                $this->db->execute('DELETE FROM account_codes WHERE owner_id = ?', [$owner]);
                $this->life->stopBrowserWork($owner);
                $this->db->execute('DELETE FROM sessions WHERE user_id = ?', [$owner]);
                $this->db->audit($owner, 'password_changed', context: ['keptDesktops'=>count($reviewed)]);
            } else {
                $this->endAccess($owner, 'password_changed');
            }
            return ['changed' => true];
        });
    }

    public function requestEmail(Principal $actor, Input $input, string $ip): array
    {
        $input->only('email', 'password');
        $user = $this->confirmPassword($actor, $input->string('password', 1, 128, false));
        $address = $this->codes->address($input, $ip, 'verify');
        return $this->db->transaction(function () use ($actor, $user, $address) {
            $owner = $this->lockVerified($user);
            $this->auth->current($actor);
            $this->codes->queue($owner, $address, 'verify');
            $this->db->audit($owner, 'verification_requested');
            return ['requested' => true];
        });
    }

    public function logoutAll(Principal $actor, Input $input): array
    {
        $user = $this->confirmPassword($actor, $input->only('password')->string('password', 1, 128, false));
        return $this->db->transaction(function () use ($actor, $user) {
            $owner = $this->lockVerified($user);
            $this->auth->current($actor);
            $this->endAccess($owner, 'signed_out_all');
            return ['signedOut' => true];
        });
    }

    public function resetPassword(Input $input, string $ip): array
    {
        return $this->codes->reset($input, $ip, function (string $owner, string $hash): void {
            $this->db->execute('UPDATE users SET password_hash = ? WHERE id = ?', [$hash, $owner]);
            $this->endAccess($owner, 'password_reset');
        });
    }

    /** Retire credentials and grants without deleting the user's activity history. */
    private function endAccess(string $owner, string $reason): void
    {
        $now = time();
        $this->life->advanceSafety($owner);
        $this->life->stop('owner_id = ? OR sender_id = ?', [$owner, $owner], $reason);
        $this->life->endLinks($owner, $reason);
        $this->db->execute('DELETE FROM sessions WHERE user_id = ?', [$owner]);
        $this->db->execute('DELETE FROM desktop_accounts WHERE device_id IN (SELECT id FROM devices WHERE owner_id = ?)', [$owner]);
        $this->db->execute('DELETE FROM account_codes WHERE owner_id = ?', [$owner]);
        $this->db->execute('DELETE FROM permissions WHERE owner_id = ?', [$owner]);
        $this->db->execute('DELETE FROM group_grants WHERE owner_id = ?', [$owner]);
        $this->db->execute('UPDATE invitation_links SET revoked_at = ? WHERE owner_id = ? AND revoked_at IS NULL', [$now, $owner]);
        $this->db->execute("UPDATE devices SET generation = NULL, live_until = 0, permissions = JSON_ARRAY(),
            digest = CONCAT('retired-', id), expires_at = LEAST(expires_at, ?) WHERE owner_id = ?", [$now, $owner]);
        $this->db->execute("UPDATE open_links SET enabled = 0, revoked_at = COALESCE(revoked_at, ?),
            digest = CONCAT('retired-', id), pin_hash = NULL WHERE owner_id = ?", [$now, $owner]);
        $this->db->audit($owner, $reason);
    }

    public function delete(Principal $actor, Input $input): array
    {
        $user = $this->confirmPassword($actor, $input->only('password')->string('password', 1, 128, false));
        return $this->db->transaction(function () use ($actor, $user) {
            $this->lockVerified($user);
            $this->auth->current($actor);
            $this->life->stop('owner_id = ? OR sender_id = ?', [$actor->owner, $actor->owner], 'account_deleted');
            foreach ($this->db->all('SELECT id FROM shared_groups WHERE owner_id = ?', [$actor->owner]) as $group) {
                $this->groups->stopGrants($group['id']);
            }
            $this->db->changed($actor->owner);
            $this->db->execute('DELETE FROM users WHERE id = ?', [$actor->owner]);
            return ['deleted' => true];
        });
    }
}
