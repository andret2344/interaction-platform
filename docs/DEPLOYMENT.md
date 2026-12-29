# Running the service

## Account mail transport

The [mail worker](../backend/bin/mail.php) polls the same database independently of HTTP and delivery. A development Compose stack uses a private, local-only mailbox in the mail container at `/app/backend/var/mail`. For native dev or test runs set `YR_MAILBOX` to an absolute, private 0700 directory outside any web root and run `php backend/bin/mail.php --work` against the same isolated database. Read only the test recipient’s file locally. Never publish this directory or include it in support logs. The worker removes its development messages after 15 minutes. Use `--once` for one bounded batch.

The [official production origin](../contracts/service-origin.txt) is `https://yoursremotely.app`. The owner has registered the domain. No service is live there. The examples below are for a later authorized deployment. Configure the [mail service](../infra/debian/yours-remotely-mail.service) with a locally restricted sendmail-compatible relay for the domain's no-reply address. The production worker refuses reserved `.invalid` domains, a development mailbox or PHP mail logging. Verify sender authentication, relay delivery, suppression, retention, privacy and systemd sandbox compatibility with an approved test domain before enabling the unit. This repository includes no external relay, credentials or live delivery evidence. Stop the mail worker before a restore and quarantine old codes before restarting it.

Use the [README](../README.md) to start development. This guide describes a single-origin, single-gateway deployment. None of the workflows publishes or deploys a service. The examples below assume control of the host, DNS, a certificate and the service data. Run them only on a host designated for this purpose.

## Local containers

Use Docker Engine with Compose v2.40 or newer, Git and OpenSSL. On Windows use Docker Desktop in Linux container mode or an equivalent Linux engine and the PowerShell initializer. From a clean checkout run the following.

```sh
./scripts/init-env
docker compose config --quiet
docker compose build migrate web
docker compose up -d --wait --wait-timeout 180
docker compose ps -a
curl -fsS http://127.0.0.1:5173/api/v1/health
```

The API, mail, migration and WebSocket services share the local `yours-remotely-service:dev` image. Build it through `migrate` before the first start. The short-lived migration container should exit successfully. The five services with health checks should be healthy. Confirm the local mail worker stays running and produces a verification message for a synthetic address. The single public entry point on this machine is `http://127.0.0.1:5173`. Use this exact origin in a browser. Desktop review builds already target it. The proxy sends API requests to PHP's development server and upgrades `/ws` to Workerman. Development IP limits are shared at the proxy. The PHP built-in server and plain HTTP are for loopback only.

* The initializer preserves an existing `.env`. Do not copy blank passwords from `.env.example`. Restrict its file permissions to the local user. Avoid printing the resolved Compose config, shell tracing or recording HTTP traffic.
* MySQL persists in the project volume. Redis state is temporary. Host tools reach MySQL on 33306 and Redis on 36379, both on loopback. Keep this stack off shared or untrusted hosts. Never port-forward it as a public demo.
* Rebuild after changing source. Stop with `docker compose down`. Preserve the volume and the matching `.env`. Replacing the file alone will not rotate MySQL users. Back up the database before changing it. Avoid volume removal when keeping any data.
* Use `docker compose exec -T api php bin/prune.php --dry-run` to inspect aggregate cleanup counts. No cleanup schedule is installed in development.

## Optional synthetic members

From a personal checkout with Python 3.11+ and the local stack running, use `python3 scripts/demo.py --create`. The script makes two ordinary synthetic accounts through the loopback API, links them as friends, creates a private group and seeds two flows and voluntary rewards for Sam. It never grants access to a device. No desktop or link is created. The two registrations count toward the usual per-IP quota.

Open the ignored `.runtime/demo-accounts.json` in a private editor. It holds generated credentials. Use separate browser profiles for the two members. Do not copy the file to CI logs, tickets or a shared drive. Keep this checkout private, particularly on systems that inherit directory ACLs. Use `python3 scripts/demo.py --remove` on the same local stack to sign in as each generated member and delete their accounts and associated data. This also cleans up a partial setup. Avoid storing anything you want to keep on these accounts. The command cannot delete a user whose generated sign-in has stopped working.

## Conventional Debian deployment

The templates in [infra/debian](../infra/debian) target Debian 13, systemd, nginx, PHP 8.4 CLI and FPM, Oracle MySQL 8.4 LTS and Redis 7 or newer. Use security-patched versions. Do not substitute Debian's default MariaDB packages without a compatibility review. Enable time synchronization, keep clocks within five seconds and allow inbound HTTPS only, plus the required restricted administration and certificate-validation paths. The PHP worker listens on loopback. Never expose its port, FPM socket, MySQL or Redis to the Internet.

### 1. Build on a trusted Linux machine

Use Git, GNU tar, PHP 8.4 with the extensions in [composer.json](../backend/composer.json), Composer 2, Node 24, npm and Python 3.11+. Run tests and dependency audits as described in [TESTING.md](TESTING.md). Use a clean, reviewed commit.

```sh
python3 scripts/package-service.py
cd artifacts
sha256sum --check Yours-Remotely-service-*.tar.gz.sha256
```

The script reads a limited set of tracked paths at HEAD. It installs production PHP dependencies from the lockfile without plugins or scripts, checks the platform, builds the Vue app from `npm ci` and inspects the archive members. The resulting archive contains `REVISION`, `backend` including vendor and migrations, `contracts`, `infra/debian` and `web/dist`. The generated `web/dist/third-party-notices.txt` carries the terms for bundled web dependencies, including the font and icon set. Serve it at the root with the static files. It is also available for download in Settings. Keep build dependencies off the runtime host. Verify the SHA-256 against a value obtained through a trusted channel. Checksums do not prove authorship.

On pushes to `develop/**`, the [platform workflow](../.github/workflows/ci.yml) retains the tested service archive and its checksum as the `yours-remotely-service-bundle` artifact for seven days. Use a successful run of the intended revision. Unzip the Actions download in an empty directory, compare the inner tarball digest with the **Confirm the tested archive before handoff** step and check the full commit ID before extracting. The separate Windows testing filesystem is disposable and contains no deployment bundle.

```sh
sha256sum --check Yours-Remotely-service-*.tar.gz.sha256
tar -xOf Yours-Remotely-service-*.tar.gz REVISION
```

### 2. Prepare the machine

The following host commands assume a root shell, except for application services, which always run unprivileged. Use an existing organizational provisioning process for the MySQL 8.4 LTS repository, backups, firewall, TLS and system updates. On a dedicated host install the runtime components. The instance launched by `yours-remotely-api.service` uses its own pool and Unix socket. Disable a default pool only if you know it is unused.

```sh
apt-get update
apt-get install --no-install-recommends nginx php8.4-cli php8.4-fpm php8.4-mysql php8.4-mbstring php8.4-xml php8.4-opcache redis-server ca-certificates
php-fpm8.4 -i | grep -E '^Opcode Caching => Up and Running$'
php8.4 -r 'foreach (["pdo_mysql","mbstring","pcntl","posix"] as $e) if (!extension_loaded($e)) exit(1); exit(defined("PASSWORD_ARGON2ID") ? 0 : 1);'
useradd --system --user-group --no-create-home --shell /usr/sbin/nologin yours-remotely
useradd --system --user-group --no-create-home --shell /usr/sbin/nologin yours-remotely-migrate
install -d -o root -g root -m 0755 /srv/yours-remotely/releases
install -d -o root -g root -m 0700 /etc/yours-remotely
```

Allocate memory for PHP-FPM concurrency and the database. Each concurrent password operation uses 64 MiB in Argon2id alone. The sample caps the regular pool at six workers and reserves a separate queue with up to two more workers for withdrawal and receiver decisions. Include both pools in the database connection and memory budgets. Size them from actual latency and memory measurements. Confirm that OPcache is running in FPM itself. It caches PHP bytecode independently of the browser and the CLI.

The nginx map sends safety and availability changes, blocks, browser logout, guest exit, request decisions, cancellation, reporting, flow termination, link and device edits, group roster changes and individual revocations to the withdrawal socket. An unavailable socket can fall back to the regular one on connection error. Both use the same PHP entry point, configuration and authorization. Password and PIN checks, signup, enrollment, account deletion and routine reads use regular workers. This limits queueing behind password verification. Both pools still share CPU, storage and locks. Protect both sockets and monitor them separately. Apply the FPM and nginx files together when upgrading or rolling back.

The [local concurrency check](TESTING.md#live-suites) exercises foreground Stop during overlapping reads. Monitor the FPM listen queue, warnings about the worker limit, process memory, DB connections, Redis latency and socket cut-off time together. A single busy interval can be a transient burst. Sustained queues or delays on withdrawal require lower admission or more tested capacity. Reserve memory for simultaneous Argon2id work, the database, gateway and OS before increasing the worker count. Avoid response caching on private routes.

The Compose PHP containers bound DNS resolution attempts to keep the event loop responsive if a stopped cache loses its Docker name. Connection timeouts alone may exclude time spent resolving hostnames. On Debian prefer loopback addresses for same-host data services. If using private DNS, bound lookup delays and test service loss as well as startup. The [recovery test](TESTING.md#cache-outage-and-gateway-recovery) measures Stop while Redis is unavailable.

A single gateway admits up to 250 total connections and 24 pending handshakes. Those limits bound admission and do not establish throughput. Keep one gateway per database. Starting another retires the first gateway's live generations.

Create the database with `utf8mb4`. Provision two distinct MySQL users restricted to the application host, with separate generated passwords using your secret manager. Avoid passwords in shell history or SQL logs. For users already provisioned at `127.0.0.1`, the grants for these migrations are as follows.

```sql
CREATE DATABASE yoursremotely CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
GRANT SELECT, INSERT, UPDATE, DELETE ON yoursremotely.* TO 'yr_app'@'127.0.0.1';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, INDEX, REFERENCES, DROP
    ON yoursremotely.* TO 'yr_migrate'@'127.0.0.1';
```

Use local TCP protected by the host boundary. The included PDO settings do not configure remote database TLS. Require a dedicated Redis instance on loopback with access controls, protected mode and no external listeners. Redis holds short-lived tickets, desktop handoff references, guest aliases, rate limits and wake-up hints. Disable persistence for these keys, limit memory and prefer `noeviction`. Use a separate ACL user with the key pattern `~yr:v1:*`. Grant only the commands needed by Predis and the application. The local verification uses `+auth +ping +select +setex +getdel +incr +expire +ttl +scard +sadd +spop +eval (+get ~yr:v1:handoff:visit:*)`. The Redis 7 selector grants GET only for the digest-keyed visit aliases. Preserve the parentheses as one ACL selector. A missing selector breaks desktop guest access even when health checks and ticket redemption pass. The built-in atomic operations need EVAL and each command they call. Use a URL with percent-encoded credentials if required and verify connectivity under that exact ACL. Redis 7 supports the conditional expiry used here. Loss of Redis invalidates unconsumed tickets and desktop aliases and can reset quotas. A guest with the original web visit can prepare another handoff while the visit is valid. Keep independent edge abuse controls.

### 3. Stage one version

Copy one reviewed archive to a private staging directory. Set `bundle` to its absolute path and verify it before extraction. No application user should have write access to this tree.

```sh
base=/srv/yours-remotely
revision=$(tar -xOf "$bundle" REVISION)
printf '%s\n' "$revision" | grep -Eq '^[0-9a-f]{40}$' || exit 1
release="$base/releases/$revision"
mkdir -m 0755 "$release"
tar --no-same-owner --same-permissions -xzf "$bundle" -C "$release"
cd "$release/infra/debian"
install -m 0644 yours-remotely-*.service yours-remotely-prune.timer /etc/systemd/system/
install -m 0644 php-fpm.conf php-worker.inc /etc/yours-remotely/
install -m 0644 yours-remotely.nginx /etc/nginx/sites-available/yours-remotely
```

On first installation create `/etc/yours-remotely/service.env` from `service.env.example`. Set `APP_ENV=prod`, the exact HTTPS origin without a trailing slash, database name, host, port and `SOCKET_LISTEN=127.0.0.1:8790`. Each unit sets its database username. Do not put credentials in this environment file. Set up three root-owned mode 0600 files, one value per file without quotes. A single final newline is fine.

| File under `/etc/yours-remotely/` | Value |
| --- | --- |
| `mysql-password` | Normal application database password |
| `migration-password` | Schema migration user's separate password |
| `redis-url` | Full private Redis URL, for example `redis://127.0.0.1:6379/0` for a local isolated test |

systemd mounts these with `LoadCredential`. Only the migration unit receives the schema user's password. The API master's group is `www-data` so nginx can reach both mode 0660 sockets. PHP-FPM clears the general environment and allows only the settings listed in `php-worker.inc`. The gateway writes runtime files to its private directory in `/run`. Do not use verbose FPM config dumps in logs.

Verify `APP_ORIGIN=https://yoursremotely.app` and the matching apex hostname in the nginx template with `./scripts/verify-debian --check-origin`. This performs an offline consistency check. Supply a valid full certificate chain and its protected private key at the configured paths. Check the renewal and reload procedure before enabling HSTS. A dedicated origin keeps unrelated scripts out of the service worker's scope. Use a separate rejecting default virtual host for other names. Adjust IPv6 listeners if unavailable. No inbound Forwarded or X-Forwarded-For value supplies client identity here. With a trusted edge, explicitly restrict nginx real-IP handling to that edge's addresses.

### 4. Migrate and start

Take and verify an encrypted snapshot first. On an upgrade, drain requests, notify clients, take the site out of rotation and stop `yours-remotely-api`, `yours-remotely-realtime` and `yours-remotely-mail` before changing the symlink. Wait for any retention job to finish. Run these commands in order, checking each result before continuing.

```sh
ln -s "$release" "$base/next"
mv -Tf "$base/next" "$base/current"
systemctl daemon-reload
systemd-analyze verify /etc/systemd/system/yours-remotely-*.service /etc/systemd/system/yours-remotely-prune.timer
systemctl start yours-remotely-migrate.service
# Enable mail only after reviewing the relay and sandbox as described above.
systemctl enable --now yours-remotely-api.service yours-remotely-realtime.service yours-remotely-mail.service
test -S /run/yours-remotely-api/api.sock
test -S /run/yours-remotely-api/withdrawal.sock
ln -s /etc/nginx/sites-available/yours-remotely /etc/nginx/sites-enabled/yours-remotely
nginx -t
systemctl reload nginx
```

Create the nginx symlink only once. The migration service is a one-shot command. Check its result and the migration checksums before enabling traffic. The CLI acquires a named database lock, applies numbered SQL files in lexical order and rejects changes to an applied file. MySQL DDL may commit each statement. For the link and visit indexes, a retry verifies the complete column order and index properties before accepting an existing index. A conflicting index must be investigated. Never edit an applied migration or assume a multi-file rollback.

Only after an authorized deployment, check the public health endpoint, the private status of MySQL and Redis, a browser session, a real WebSocket handshake and disconnect, and verification and recovery mail, a desktop handoff and the [live scenario](TESTING.md#live-guest-and-tray-acceptance) in a staging environment before opening access. The health endpoint checks SQL and Redis. Only a live socket test verifies the gateway. Use a synthetic account. Do not capture request headers, payloads, PINs, fragments or cookies in monitoring.

```sh
systemctl is-active yours-remotely-api yours-remotely-realtime yours-remotely-mail
curl --fail --silent --show-error https://yoursremotely.app/api/v1/health
systemctl enable --now yours-remotely-prune.timer
systemctl list-timers yours-remotely-prune.timer
```

Review [retention](SECURITY.md#data-lifecycle) before enabling the timer. The daily unit applies deletion rules with aggregate-only output. To inspect the counts first, run the following transient one-shot under the same runtime credentials.

```sh
systemd-run --wait --pipe --collect --uid=yours-remotely --gid=yours-remotely \
  -p EnvironmentFile=/etc/yours-remotely/service.env \
  -p Environment=MYSQL_USER=yr_app \
  -p LoadCredential=mysql-password:/etc/yours-remotely/mysql-password \
  -p LoadCredential=redis-url:/etc/yours-remotely/redis-url \
  /usr/bin/php8.4 /srv/yours-remotely/current/backend/bin/prune.php --dry-run
```

### Review abuse reports

Use a restricted operator terminal with the runtime database credentials, in the same environment as the cleanup command. Keep the output private. Disable command tracing and session recording for this output. Do not copy it to logs, public tickets or metrics. There is no browser endpoint. On Debian the one-shot example above can run `reports.php` in place of `prune.php`, using `--pipe` to keep the output in the private terminal.

```sh
php backend/bin/reports.php list
php backend/bin/reports.php list "$cursor"
php backend/bin/reports.php handle "$interactionId"
```

* Review pending reports regularly. Each page contains up to 50 reports, oldest first. Use the exact `next` cursor for the next page. A null cursor ends this pass. Start over for newly submitted reports. Times are Unix seconds. Each row gives the interaction reference, reason, reporter account reference and either the reported member reference or the Open Link reference. An Open Link does not identify a visitor.
* Verify the context under your service’s access rules. Reports are allegations. Take any justified action separately before marking the record handled. This command only changes the queue. A successful response includes `changed` so repeating the command does not move the handling time. Exit statuses 1, 2 and 3 indicate service failure, invalid arguments and an absent or expired record respectively.
* Migration 018 removes the dependency on interaction history and backfills existing report references. Stop older workers before migration and restart only after the checksum is recorded. Re-running after interruption checks the committed table change and resumes the backfill. The daily prune job removes unhandled reports at 90 days and handled ones at 30 days, both measured from filing. Earlier account deletion still applies. Check the [data lifecycle](SECURITY.md#data-lifecycle) and alert on missed cleanup.

### Maintenance and recovery

* Alert on unavailable health, socket failures, worker restarts, high acknowledgment latency, clock drift, exhausted memory, prolonged DB lock waits, failed cleanup and backup age. Track counts without user IDs or contents. Disable access logs, tracing of bodies and debug errors at every upstream. Keep SQL general logs off. Restrict journals and limit their lifetime. Configure human-reviewed IP admission limits that leave safety and account deletion reachable.
* Rebuild from updated lockfiles and patched runtimes. Stage a new release directory. Restart the API, gateway and mail worker on every switch to clear long-lived PHP state, OPcache and old generations. Do not overlap gateway instances. Maintain the prior hashed web assets during a rolling frontend transition or require open tabs to reload.
* Roll back by stopping all three services, checking schema compatibility and atomically repointing `current` to the previous reviewed directory. Restore matching unit and proxy configuration, reload systemd and nginx, restart, then repeat health and synthetic checks. For incompatible schema changes prefer a forward repair. Never discard newer member or consent records for a quick rollback.
* Encrypt restricted backups and test restore in isolation. Keep restored systems offline until all post-snapshot deletions, blocks and revocations have been reconciled. If in doubt, revoke restored sessions, devices, links and grants, cancel active requests and runs, and clear the dedicated ephemeral store before opening access. Rotate secrets through the secret manager and restart all consumers. Never use live backup data for routine tests.
* For an unprivileged local routing test see the [packaged service test](TESTING.md#check-a-packaged-service-on-debian). Use `scripts/verify-debian --release "$release"` on a trusted test extraction with isolated data. It exercises the real nginx and PHP-FPM binaries over loopback HTTP. The [optional TLS check](TESTING.md#https-and-secure-websockets-on-debian) also exercises verified HTTPS, cookie flags and secure WebSockets with an existing test fixture. Neither procedure configures public DNS, issues certificates, boots systemd services or certifies a production deployment.

### Withdraw access on an isolated copy

Use the following steps for a data recovery. Code rollback with a compatible current database does not require this procedure. The recovery command permanently invalidates access on its target. Work only on a separate, disposable copy. The naming checks help prevent operator errors. They cannot detect another application using the same database. Practice with the [synthetic rehearsal](TESTING.md#encrypted-recovery-rehearsal).

1. Keep the recovered system unreachable from clients and workers. Stop the API, gateway, mail worker, scheduler and cleanup timer and disconnect other writers. Retain the original encrypted media. Verify the source, integrity, completeness and recovery point of the snapshot and every required log segment before applying data. Treat SQL imports as trusted administrative operations. Keep backup keys separate from backups and restrict restore privileges to the isolated environment.
2. Restore to a new MySQL 8.4 database with a name ending in `_restore`. Replay the verified changes through the agreed recovery point, including password changes, deleted accounts and data, blocks, ended connections and ledger entries. Reconcile all later withdrawals and deletions against authoritative records. **Do not reopen** if records are missing or an old password or deleted account could become valid. The command cannot infer these facts from an older snapshot.
3. Use a reviewed release matching the recovered schema. In a separate shell select `APP_ENV=restore` and the copy's exact database name, host, port, HTTPS origin and SQL login. Use `CREDENTIALS_DIRECTORY` with a private `mysql-password` file. No Redis credential is required. The normal service refuses this environment. Verify migration checksums with the migration role first. Then use only SELECT, INSERT, UPDATE and DELETE privileges on the copy.

```sh
export APP_ENV=restore MYSQL_DATABASE=yoursremotely_restore
# Use the isolated migration login for this command
php backend/bin/migrate.php
# Switch MYSQL_USER and CREDENTIALS_DIRECTORY to the copy's restricted recovery login
php backend/bin/quarantine-restore.php --dry-run
php backend/bin/quarantine-restore.php --apply-to=yoursremotely_restore
php backend/bin/quarantine-restore.php --dry-run
```

4. Compare the aggregate counts. Require every `remaining` value to be zero. The command processes each account in one transaction. If interrupted, leave the database offline, resolve the error and repeat the same command. Already withdrawn accounts do not get another event. The operation retires desktop credentials and clears their permissions, withdraws Open Links and social links, removes PIN hashes, pending invitations and verification or recovery codes, ends browser and guest sessions, removes individual and shared group grants, cancels and scrubs running requests and flows, pauses all accounts and turns off links and rewards. It preserves reconciled password hashes, blocks, accepted connections, definitions, balances and retained history. Affected accounts receive a security log entry.
5. Apply normal retention, rotate exposed secrets and use a new empty Redis database. Do not recover old tickets, connection state or queues. Independently verify account removal, current passwords and blocks, ledger balances and the inability to use old credentials. Check the restored service privately with synthetic accounts, including reconnection, Stop and fresh enrollment. Restore traffic only after recovery review. Users must sign in again, reconnect their desktops and explicitly grant access. Record the recovery point, elapsed time and aggregate checks without personal data.
