<?php
declare(strict_types=1);

namespace YoursRemotely\Security;

use YoursRemotely\Support\{Database, Fault, Input, Secrets};

/** The queue contains a destination. Only the mail worker ever sees a generated code. */
final readonly class AccountCodes
{
    private const LIFETIME = 900;

    public function __construct(private Database $db, private Auth $auth, private Limiter $limits) {}

    public function address(Input $input, string $ip, string $purpose): string
    {
        $email = strtolower($input->string('email', 3, 254));
        Fault::require(filter_var($email, FILTER_VALIDATE_EMAIL) !== false &&
            preg_match('/^[a-z0-9._%+-]+@[a-z0-9.-]+$/D', $email) === 1, field: 'email');
        $this->limits->take('email-ip', $ip, 12, 900);
        if ($purpose === 'reset') {
            $this->limits->takeForTarget('email-reset', $email, $ip, 4, 40, 900);
        } else {
            // Unverified addresses can appear on multiple accounts. Keep the delivery ceiling.
            $this->limits->take('email-verify', $email, 4, 900);
        }
        return $email;
    }

    /** Caller holds the account row. Only a verification resend can replace a live job. */
    public function queue(string $owner, string $email, string $purpose): void
    {
        $now = time();
        $this->db->execute('DELETE FROM account_codes WHERE owner_id = ? AND purpose = ?', [$owner, $purpose]);
        $this->db->execute(
            'INSERT INTO account_codes (id, owner_id, purpose, address, send_after, expires_at) VALUES (?,?,?,?,?,?)',
            [Secrets::id(), $owner, $purpose, $email, $now, $now + self::LIFETIME]
        );
    }

    public function status(Principal $actor): array
    {
        $verified = $this->db->value('SELECT 1 FROM verified_emails WHERE owner_id = ?', [$actor->owner]);
        $pending = $this->db->value("SELECT 1 FROM account_codes WHERE owner_id = ? AND purpose = 'verify' AND expires_at > ?",
            [$actor->owner, time()]);
        return ['verified' => (bool) $verified, 'pending' => (bool) $pending];
    }

    private function digest(Input $input, bool $reset = false): string
    {
        $pattern = $reset ? '/^[0-9A-Fa-f]{20}$/D' : '/^[0-9A-Fa-f]{16}$/D';
        return Secrets::digest(strtoupper($input->pattern('code', $pattern)));
    }

    public function verify(Principal $actor, Input $input): array
    {
        $this->limits->take('verify-code', $actor->owner, 8, 900);
        $digest = $this->digest($input->only('code'));
        return $this->db->transaction(function () use ($actor, $digest) {
            $owner = $actor->owner;
            $this->db->lockUsers($owner);
            $this->auth->current($actor);
            $address = $this->db->value("SELECT address FROM account_codes WHERE owner_id = ?
                AND purpose = 'verify' AND digest = ? AND expires_at > ? FOR UPDATE", [$owner, $digest, time()]);
            Fault::require(is_string($address), 'invalid_code');
            // A competing account can never replace the owner of the unique address.
            $this->db->execute('DELETE FROM verified_emails WHERE owner_id = ?', [$owner]);
            $this->db->execute('INSERT INTO verified_emails (owner_id, address, verified_at) VALUES (?,?,?)',
                [$owner, $address, time()]);
            $this->db->execute('DELETE FROM account_codes WHERE owner_id = ?', [$owner]);
            $this->db->audit($owner, 'email_verified');
            return ['verified' => true, 'pending' => false];
        });
    }

    /** Neither the response nor a mail transport failure discloses account existence. */
    public function recover(Input $input, string $ip): array
    {
        $email = $this->address($input->only('email'), $ip, 'reset');
        $owner = $this->db->value('SELECT owner_id FROM verified_emails WHERE address = ?', [$email]);
        if (is_string($owner)) {
            $this->db->transaction(function () use ($owner, $email) {
                if (!$this->db->value('SELECT id FROM users WHERE id = ? FOR UPDATE', [$owner])) return;
                if (!$this->db->value('SELECT 1 FROM verified_emails WHERE address = ? AND owner_id = ?', [$email, $owner])) return;
                // Preserve both queued and delivered codes, including expiry and delivery attempts.
                if ($this->db->value("SELECT 1 FROM account_codes WHERE owner_id = ?
                    AND purpose = 'reset' AND expires_at > ?", [$owner, time()])) return;
                $this->queue($owner, $email, 'reset');
                $this->db->audit($owner, 'recovery_requested');
            });
        }
        return ['requested' => true];
    }

    /** @param \Closure(string, string): void $replacePassword */
    public function reset(Input $input, string $ip, \Closure $replacePassword): array
    {
        $input->only('email', 'code', 'newPassword');
        $this->limits->take('reset-code-ip', $ip, 12, 900);
        $email = strtolower($input->string('email', 3, 254));
        $this->limits->takeForTarget('reset-code', $email, $ip, 8, 80, 900);
        $digest = $this->digest($input, reset: true);
        $password = $input->string('newPassword', 12, 128, false);
        $sql = "SELECT c.owner_id FROM account_codes c JOIN verified_emails v ON v.owner_id = c.owner_id
            AND c.address = v.address WHERE c.purpose = 'reset' AND c.address = ? AND c.digest = ? AND c.expires_at > ?";
        $owner = $this->db->value($sql, [$email, $digest, time()]);
        Fault::require(is_string($owner), 'invalid_code');
        $hash = Secrets::password($password);
        return $this->db->transaction(function () use ($owner, $sql, $email, $digest, $hash, $replacePassword) {
            $this->db->lockUsers($owner);
            Fault::require($this->db->value($sql.' FOR UPDATE', [$email, $digest, time()]) === $owner, 'invalid_code');
            $replacePassword($owner, $hash);
            return ['changed' => true];
        });
    }

    /**
     * Claim one job atomically. Never hold a user lock or transaction while sending mail.
     * @param \Closure(string,string,string,string):bool $deliver Address, purpose, code, locale
     */
    public function dispatch(\Closure $deliver): bool
    {
        $now = time();
        $job = $this->db->one('SELECT c.id, c.address, c.purpose, u.locale FROM account_codes c
            JOIN users u ON u.id = c.owner_id WHERE c.digest IS NULL AND c.send_after <= ? AND c.expires_at > ?
            AND c.attempts < 3 ORDER BY c.send_after, c.id LIMIT 1', [$now, $now]);
        if (!$job) return false;
        // More than compensate for the larger distributed reset attempt budget.
        $code = strtoupper(bin2hex(random_bytes($job['purpose'] === 'reset' ? 10 : 8)));
        $digest = Secrets::digest($code);
        if (!$this->db->execute('UPDATE account_codes SET digest = ?, attempts = attempts + 1
            WHERE id = ? AND digest IS NULL AND expires_at > ? AND send_after <= ? AND attempts < 3',
            [$digest, $job['id'], $now, $now])) return true;
        try {
            $sent = $deliver($job['address'], $job['purpose'], $code, $job['locale']);
        } catch (\Throwable) {
            $sent = false;
        }
        if (!$sent) {
            $this->db->execute('UPDATE account_codes SET digest = NULL, send_after = ? WHERE id = ? AND digest = ?',
                [time() + 30, $job['id'], $digest]);
            error_log('Account mail delivery failed.');
        }
        return true;
    }
}
