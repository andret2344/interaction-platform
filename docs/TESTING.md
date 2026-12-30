# Testing and acceptance

Start at the repository root. [Progress](PROGRESS.md) records executed commands, observed failures, fixes and results. A checklist below is a procedure, not evidence that a specific machine passed it.

On Linux with `python3-yaml` installed, run `/usr/bin/python3 tests/windows_release.py -v`. It executes the release workflow's tag checks and draft shell step with temporary files, a local substitute for the GitHub CLI and no credentials. Check that bad tags, changed hashes, a moved tag and duplicate releases fail. These tests are separate from the [installed Windows checks](WINDOWS.md#hosted-windows-service-check) and creating a real draft. After the workflow change, a normal development push must run platform CI without the installer workflow.

## Test boundaries

* Use a disposable checkout, generated credentials and a **separate, empty** MySQL database and Redis database. Do not use shared accounts, an existing production database, or a working gateway that serves other users. Tests create and delete synthetic data, exercise throttling, consume wakeups and intentionally interrupt sessions. Use a single gateway per database. Stop it before running PHP unit tests.
* Do not copy tokens, credentials, link fragments, private labels or message contents into a report. Playwright disables traces, screenshots, video and retained output. Its reporter prints test names and source locations. For diagnostics use a narrow test and synthetic data. Keep application logs free of credentials, request bodies and query strings.
* The development registration limit is eight per source in ten minutes. A full production-browser run uses seven accounts. The socket suite uses one account. The two live .NET transport cases use one each. Native email recovery uses one more when the private test sink is configured. The tray scenario uses one. The Debian harness itself uses one. The local concurrency sample uses one additional account. Demo creation uses two. Run suites in their assigned isolated environments or let the window expire between them. Preserve the limits. Other rate limits are documented in [security](SECURITY.md).
* All test listeners must remain on loopback. The configured production domain is not live. Run `./scripts/verify-debian --check-origin` to verify its templates without contacting it. The desktop origin test runs for Debug, Release and Release with `-p:YoursRemotelyReview=true`. Only ordinary Release selects the production service. Keep the system clocks synchronized. Device policy expires locally with a short watchdog. A debugging breakpoint or a suspended VM may correctly close the invitation.

## Dependencies and static checks

Use a current .NET 10 SDK, Node 24 with npm, Python 3.11+, Git, OpenSSL and Docker with Compose 2.40+. The service checks below use Linux or WSL with PHP 8.4 CLI including Argon2id, PDO MySQL, mbstring, XML, DOM, XMLWriter, PCNTL and POSIX, plus Composer 2. Use a Linux PHP runtime for the gateway. Windows users can run the packaged development service through [Compose](../README.md#start-the-local-service).

```sh
./scripts/init-env
docker compose config --quiet
python3 scripts/check-assets
python3 scripts/check-docs
(cd backend && composer validate --no-check-publish && composer install --prefer-dist --no-interaction)
(cd backend && composer audit && composer analyse -- --no-progress)
(cd web && npm ci && npm audit && npm run icons && npm run build && npm test)
git diff --exit-code -- web/public desktop/YoursRemotely.Desktop/Assets
node scripts/flow-schema.mjs
node scripts/openapi.mjs
git diff --exit-code -- contracts/
dotnet restore desktop/YoursRemotely.slnx --locked-mode
dotnet build desktop/YoursRemotely.slnx --no-restore
dotnet package list --project desktop/YoursRemotely.slnx --vulnerable --include-transitive --no-restore
dotnet test desktop/YoursRemotely.Tests --no-build
```

The asset check verifies approved clip formats, peak levels and durations. Rebuilding the PWA and tray icons from the shared SVG must produce the tracked files. Composer may warn that no final project license has been chosen. Report a registry or tool error separately from a clean audit. The .NET command without `YR_TEST_ORIGIN` **skips** both live transport tests and the optional native mail test. See below to run them. To additionally validate the OpenAPI 3.1 file in an isolated Python environment with `openapi-spec-validator` installed, use `python3 -m openapi_spec_validator contracts/openapi.v1.json`.

For real current-user DPAPI checks on Windows, run `dotnet test desktop/YoursRemotely.Windows.Tests --no-build` after the solution build. Credential checks use synthetic, in-memory enrollments. They exercise origin binding, local permission reduction, opt-in and removal, malformed and expired data and protected storage. File tests use fresh temporary directories to check interrupted saves, corrupt settings and inconsistent safety flags. The three DPAPI tests and a Windows sharing violation test skip on other systems. No test reads a real user's preferences.

For browser tests install the Playwright browser with `cd web && npx playwright install chromium`, then return to the root. On Linux, an existing compatible Chromium or Chrome can be selected using `export PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH="$(command -v chromium)"`. Use a non-root session with the browser's normal protections.

## Isolated services and a fast development loop

This sequence mirrors the jobs in [CI](../.github/workflows/ci.yml). Keep the normal stack down while using the same loopback ports. Start a fresh checkout with its own `.env`. The project name below separates the QA volume from the default development volume. Use a new project name for each separate QA checkout. Do not replace credentials after initializing a volume.

In each Linux shell working on this QA stack, load the same environment. Source only the file generated by the initializer in a trusted checkout.

```sh
set -a
source .env
set +a
export COMPOSE_PROJECT_NAME=yours-remotely-qa
export APP_ENV=test
export MYSQL_DATABASE=yoursremotely_test
export REDIS_URL=redis://127.0.0.1:36379/11
```

Start the data services only. The first run of MySQL creates the selected database and grants access to the generated application user. Check the two migration runs for an initial apply followed by a no-op. The benchmark requires zero members. It times member and device snapshots before and after 5,000 historical interactions, 20,000 transitions and 5,000 expired guest links. It also checks current and older pages, including the case of 5,000 ended visits on one link, then rolls back the transaction.

```sh
docker compose up -d --wait db cache
php backend/bin/migrate.php
php backend/bin/migrate.php
(cd backend && composer test)
php backend/tests/benchmark.php
php backend/bin/prune.php --dry-run
```

PHPUnit uses the real Symfony kernel, services, MySQL and Redis. The contract test compares published operations, actors and request/response shapes with the live handlers. `RetentionTest` refuses to start cleanup when users already exist. The cache outage and failed notification tests intentionally produce sanitized connection and fallback warnings. Run `composer test -- --filter LossOfRedis` from `backend` for a kernel-only check that uses an unreachable socket and leaves the shared test cache running. Narrow the set with `cd backend && composer test -- --filter OpenLinksTest`. A failed migration checksum requires investigation. Never edit an applied migration.

Start the next three commands in **separate terminals**, from the repository root, with the same QA environment loaded in the PHP terminals.

| Process | Command |
| --- | --- |
| HTTP pool | `PHP_CLI_SERVER_WORKERS=4 php -d display_errors=0 -S 127.0.0.1:8789 backend/public/index.php` |
| Gateway and flow scheduler | `php backend/bin/realtime.php start` |
| Vue development server | `cd web && npm run dev` |

To include email verification and recovery, use a fresh private directory outside the web root (mode 0700). Export its absolute path as `YR_MAILBOX` with `APP_ENV=test` in the test shells and a fourth terminal running `php backend/bin/mail.php --work`. Never use a real address, relay or personal mailbox. The CI service job runs the native test in a separate disposable instance with its own Redis database. Browser recovery shares its existing guest scenario account.

Restart the long-lived gateway after editing service code. For a production PWA test, stop Vite dev first and use `cd web && npm run build && npm run preview`. Use one frontend on port 5173. The compiler builds the service worker only for a production build. Use a fresh browser profile when switching between development and the cached shell.

## Live suites

Choose a set that fits the registration limits. For example, run the protocol and production-browser rows together. Run the live .NET and desktop acceptance rows on a separate local Compose test stack, as CI does. The main [Compose stack](../README.md#start-the-local-service) serves the frontend on port 5173 and keeps the raw HTTP and WebSocket ports private.

| Check | Command from the repository root | Expected evidence |
| --- | --- | --- |
| Readiness | `curl -fsS http://127.0.0.1:5173/api/v1/health` | Version 1 and status ready |
| Protocol | `node --test tests/realtime.mjs` | Real listeners on 8789 and 8790. Origin, path, text framing, ticket, ACK, generation, replay, concurrent single-use, revocation and stop checks pass. Use `TEST_API` and `TEST_WS` for alternative local ports. |
| Web | `cd web && npm run test:e2e` | Real HTTP and socket traffic. Two-account and mobile guest cases use a protocol test receiver. This row alone does not check native windows. |
| Production browser | `cd web && YR_TEST_PWA=1 npm run test:e2e` | Includes the offline shell and private-cache exclusion. Test against the built site. |
| Live device | `YR_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test desktop/YoursRemotely.Tests --no-build` | Enroll with no permissions, then authorize explicitly and receive through C# HTTP and WebSocket. Exercise all 14 Polish catalog examples and validate results. The native mail case skips without the private test sink. With it, verify native signup, two isolated desktops, recovery with the first code after a repeated request, failed code reuse, old credential rejection, fresh login and sign-out everywhere. |
| Offline native | `./scripts/verify-tray --playground` | Compact layout at 616×364, draft preservation on resize, all 14 examples, positions, color swatches, challenge completion, actual image selection, a private browser stand-in, three clip choices, software playback, cancellation, local stop persistence and Exit |
| Scaled native | `./scripts/verify-tray --scaling` | Exercise Avalonia on a private 2360×1620 X display with scale factors 1, 1.25, 1.5, 1.75 and 2. Check login, signup, appearance switching, Message, Overlay, emergency controls, compact layout, tray restore and a second process after Exit at each scale. At 150%, delete one safety field from the disposable profile and check that `--startup` shows the paused warning and keeps the receiver locked down after Exit. A local test server then returns a ticket timestamp ten minutes ahead or behind. Check English and Polish clock advice across retries, the tray, visible Stop at 850×555 and 616×364 and refusal to upgrade to a socket. This test leaves host time and DPI unchanged. |
| Full native | `./scripts/verify-tray` | Real browser, backend, tray icon, enrollment in a deliberately moved window, hidden receiver, OCR, disconnection, recovery, cancellation and process shutdown |
| Debian | `./scripts/verify-debian` | Service templates, private PHP-FPM, nginx, headers, SPA fallback, cookie handling and authenticated device traffic. Run with the isolated gateway available and port 5173 free. |
| Local concurrency | `./scripts/verify-debian -- node --test tests/pilot.mjs` | Requires `APP_ENV=test`. Measure bounded owner reads, Stop during traffic and withdrawal across multiple active receivers. |
| Visit history | `cd web && YR_TEST_PAGED_HISTORY=1 npm run test:e2e -- e2e/history.spec.ts` | With a fresh guest exchange window, open 30 real visits and leave one active. Check throttling in both languages and manage the active visit by keyboard from page two. Wait for the real one-minute limit to expire and confirm exactly one manual retry. Uses one account. |

Before running the native rows, install the [Linux tray test dependencies](#live-guest-and-tray-acceptance).

### Additional browser engines

The browser compatibility job uses one fresh Compose stack. Each command consumes four synthetic registrations. Let the rate limit window expire or use another isolated stack before running other suites. From the repository root with the stack running and web dependencies installed, use the commands below. Playwright's `--with-deps` option also installs host libraries on supported Linux machines. On a prepared host omit that option.

```sh
cd web
unset PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH
npx playwright install --with-deps firefox webkit
YR_TEST_PWA=1 npm run test:e2e -- --browser firefox e2e/guest.spec.ts e2e/flows.spec.ts e2e/offline.spec.ts
YR_TEST_PWA=1 npm run test:e2e -- --browser webkit e2e/guest.spec.ts e2e/flows.spec.ts e2e/offline.spec.ts
```

The guest suite uses Playwright request interception to drop one fetch or delay a real response. Service worker registration is disabled in the intercepted contexts so WebKit delivers these requests to the test. The PWA, flow and native tray suites keep service workers enabled.

These are desktop browser engines with responsive viewports. Repeat on actual phones to check the virtual keyboard, safe areas, browser history and installation behavior.

### Debian routing and local concurrency

The Debian check uses `nginx`, `php-fpm8.4`, `php8.4` and `systemd-analyze` on Debian 13. It runs under a normal user in a temporary directory, substitutes a loopback listener for TLS and never starts system units. Use `./scripts/verify-debian -- bash -ec 'cd web && YR_TEST_PWA=1 npm run test:e2e'` with an available registration window to exercise the full frontend through FPM. [Production deployment](DEPLOYMENT.md) still requires host, DNS, TLS, isolation and backup checks.

The Debian harness temporarily detaches each of its private PHP-FPM sockets in turn. Two expected nginx connection failures are visible in this local test. Ordinary health reads must return 502 while the regular socket is missing. Require 401 for unauthenticated Stop, then verify device Stop and owner revocation. With only the withdrawal socket missing, require a successful authenticated Stop through the regular pool and a single increase in the safety revision. Always restore the test sockets.

The local concurrency check targets only `127.0.0.1:5173`. It measures 20 batches each of 1, 3, 6 and 9 simultaneous reads using the same synthetic account. The sample includes paged links and both paged activity endpoints. In three separate guest interactions, the owner submits Stop alongside a batch of reads. A fourth measurement overlaps six legitimate desktop enrollments with Stop. The test records the time to the HTTP confirmation and the first device snapshot showing pause, link suspension and no active requests. It checks the cancelled history, rejects reuse of the visit, resumes and verifies no replay. Allow memory for six concurrent password checks. The pilot uses all ten login proofs for its synthetic handle, plus one other enrollment for the Debian harness. Keep within 30 proofs per source in five minutes.

The pilot and the live protocol suite both exercise a further race using the same account. The original receiver stays connected. Three new devices each have their own link, three visits and one executing request. Check that the request reaches only its intended receiver and sending visit. Six more guests attempt to send as one device invokes Stop. Submissions must find the recipient busy or the visit revoked. Every active receiver must drop the grants and work. Every guest must lose access. A stale completion and an outdated resume from another device must fail. After a fresh resume and reactivation, check that devices receive no replay and all nine credentials remain invalid. Retire the devices independently.

The reported last snapshot time is measured from the start of the race to receipt on the slowest of the three active test sockets. Service timings exclude UI rendering, WAN latency and the physical device. Compare repeated runs on the target hardware before adjusting worker counts. Use only a disposable test stack.

Stop foreground processes with Ctrl+C. To stop the QA data services, use `docker compose down` with the **same QA project name**. Keep the volume and matching credentials together. Test cleanup deletes generated accounts, except after an abrupt interruption. Inspect your disposable QA stack before a rerun.

### What the tests protect

| Area | High-value failure cases |
| --- | --- |
| Account and session isolation | Password changes across two active browsers, default retirement of receiver and desktop account credentials, opt-out bound to a reviewed list, concurrent enrollment, expired socket tickets, login session limits, wrong password, missing origin protection, duplicate handle, cross-account object IDs, revoked browser and device sessions, changed cookie in another tab, stale profile and safety updates, deletion |
| Open Links | Bad bearer and PIN, changed payload, expiry, wrong link, concurrency, single-use race, simultaneous requests, guest removal, emergency and active revocation. Test blocked site storage and a second fragment in the same tab. Check older links and visits, including a live session on an older page. Delay an actual HTTP response until a cancellation arrives and check that the old status never returns. |
| Limit access | Withdraw one type from an active link. Check cancellation of affected interactions, continued access for other types, unchanged guest ID and a fresh selection if the selected action vanished. Test simultaneous edits, a disabled link and the last removal. |
| Browser recovery | Hold the socket close handshake, advance both clocks, deliver stale frames, drop the guest network and reconnect. Confirm the button is disabled immediately, a draft survives the outage, the same visit returns and no request is submitted automatically. |
| Abuse reports | Verify that a report alone stops one visit. Revoke the originating URL during a report, check a new visit fails and unrelated links survive. Block a member from a report, verify cancellation and loss of friendship and grants. Reject foreign targets and mismatched actions. Exercise the operator command in the private test database, including a 51-item same-second queue, invalid arguments, retries, history and device removal, account erasure, 30-day handled and 90-day unhandled retention. |
| Request timeline | Check participant-only reads, identical 404s for foreign and missing requests, device label privacy, ordered same-second events, terminal cleanup and deletion. Open details with the keyboard. In a phone-sized Safety Center, end the correct one of two visits to the same link and check the other can still send. |
| Clock and expiry | With a synthetic clock verify the five-second raw boundary on both sides, a distinct failure at six seconds, stable measured offsets, slow or malformed samples, a frame older than the ticket, an attempted change of sample, suspend with no monotonic tick, clock correction after suspend, a frozen wall clock, 400 ms updates after rollback, handoff expiry and ticket refusal. In an isolated Windows VM with a local test endpoint, check receipt with a stable 90-second offset in each direction and a ticket round trip below one second. At ten minutes of skew, check that work stops and the tray and dashboard give EN/PL clock advice. Synchronize Windows and verify automatic reconnection without replay. Never change a shared host clock. |
| Desktop | Unapproved fields, invalid Unicode direction controls, false grant, unsafe origin, redirect, wrong device receipt, expiry extension, clock rollback, duplicate delivery, old generation, delayed claim and start receipts, interrupted permission save and stale stop confirmation |
| Friends and groups | Pending invitation has no permission. Scope is directional and device-specific. A stale editor cannot reinstate a withdrawn grant. Membership changes, group size limits, blocks and revocation interrupt delivery. |
| Flows | Ambiguous JSON imports, invalid edges and cycles, unreachable nodes, unknown actions, bounded delays, manual and task triggers, changed definition, decision branch, preview without side effects, permission loss and cancellation during waits |
| Effect boundaries | Shared invalid URL and pixel fixtures. Single browser handoff to an isolated test handler, real PNG selection, click-through and local-only character transformation. No sound popup or automatic restart. |
| UI and privacy | Keyboard movement, phone layouts, English and Polish, light and dark styling, axe checks on selected pages, no private service worker cache, token scrubbing, failed read recovery, per-visit history, security log paging, Stop in mobile menus and dialogs, delayed visit responses after withdrawal and unsaved flow navigation |

Axe checks complement keyboard and assistive-technology testing. They do not establish accessibility conformance.

### Cache outage and gateway recovery

Use a fresh checkout with its own `.env`, a local Docker engine, Node 24 and the normal development ports free. The [live test](../tests/compose-recovery.mjs) deliberately stops **its own** Redis container and restarts the gateway with no shutdown grace period. This interrupts clients and discards the stack’s ephemeral ticket and limit data. Run it last on a disposable stack. Never reuse an existing project or select a remote Docker context.

```sh
./scripts/init-env
export COMPOSE_PROJECT_NAME="yr-recovery-$(openssl rand -hex 6)"
docker compose build migrate web
docker compose up -d --wait --wait-timeout 180
YR_DISPOSABLE_STACK=1 node --test tests/compose-recovery.mjs
docker compose down
```

The test checks the explicit opt-in, the project name and the loopback web listener. It uses a single synthetic account. The hosted Compose job runs this case after the two guest accounts, two live .NET accounts, one tray account and two demo accounts. That uses the eighth registration before any interruption.

1. With one pending and one executing guest request on different links, remove Redis. Health, new tickets, new visits and new submissions must return 503. Revoke one link. Only its invitation should end.
2. While Redis is unavailable, submit Stop. Require a confirming device snapshot, both cancellations, a closed guest session and a rejected late result. Log only elapsed timings. Periodic reconciliation may be slower than a change notification.
3. Bring back an empty cache. Existing credentials must stay revoked. Resume and link activation must be deliberate. A new visit through the unrevoked link may start a new interaction.
4. Interrupt and restart the gateway while that interaction is running. Check for an offline device, cancellation, rejection of the old result, a fresh generation with no replay, then successful delivery and cancellation of a new request.

In the event of an interrupted test, check `docker compose ps -a` with that exact project name and shut down the disposable stack. A stopped service, synthetic account or persistent QA volume can remain after an interruption. This check covers the local data path. Rehearse voluntary withdrawal during partial outages on the intended pilot hardware as well.

### Keyboard and screen reader checks

Repeat these steps in both languages, with a narrow viewport and a full-size window. Use synthetic data. Check with Narrator on Windows and with the mobile device’s own screen reader.

1. Tab to **Create an account** and press Enter. Check that the account form heading receives focus and the browser title changes. Switch back to sign-in. Language changes should update the title without disclosing a handle or any request text.
2. After signing in, use **Skip to content**, then navigate between sections. On a phone, open the menu with Enter. Focus starts on **Close menu**. Escape should return to the opener. Selecting a different section moves focus to the named main area. Tab and Shift+Tab should keep controls visible below the sticky header.
3. Open an account form. Verify that Stop remains reachable and receives no automatic focus. Check that an unsuccessful Stop is announced, remains visible on dismissal and can be retried. Live background changes must not interrupt typing or move focus.
4. In a separate guest window, submit a wrong PIN. Check that focus returns to the field and the error explains what happened. Submit the real PIN with Enter. Check the guest heading, connection status, allowed types and expiry. When the request is pending, the **Cancel request** button should identify its request and state. Activate it with the keyboard. Check announcements for cancellation, revocation and expiry without continuous repetition.

## Encrypted recovery rehearsal

On Linux, use a regular user with Python 3.11+, PHP 8.4 with the service extensions, Oracle MySQL 8.4 (`mysqld`, `mysql`, `mysqldump`), Redis 7+ and `age` with `age-keygen`. Have the binaries on PATH, reserve about 1 GiB of temporary storage and allow loopback connections. The rehearsal accepts no existing database, credential or backup. Run from the checkout after installing backend dependencies, or point it at the verified service extraction.

```sh
./scripts/verify-restore
./scripts/verify-restore --release "$release"
```

The [test harness](../scripts/verify-restore) creates two empty MySQL instances below a private directory in `/tmp`. The source listens only on loopback. The target accepts only a local socket. Each has a separate socket-only cache and generated credentials. The [fixture](../tests/restore.php) uses the service to create five accounts, access grants, a link with a PIN, a guest, an active message, a running flow and a balance. With writes stopped, a read-only account exports a transactional snapshot. A disposable age identity encrypts the archive. A truncated archive must fail verification before any SQL import.

The test then deletes one account, blocks another member, and changes a password on the source. It uses file and position replication to bring the restored snapshot through those real transactions, checks the recovery point and disconnects replication. It exercises the [offline quarantine command](DEPLOYMENT.md#withdraw-access-on-an-isolated-copy), including wrong targets, dry runs, an injected transaction failure and restart. It verifies cancellation, content removal, password and block integrity, retired credentials and retained history. Temporary data, credentials and processes are removed on exit.

This is a synthetic rehearsal with a reachable source. In a disaster, the full snapshot, protected binary logs and their trusted recovery coordinates must survive independently. The rehearsal does not test the operator's remote backup provider, key custody, outage duration or production recovery point.

## Check a packaged service on Debian

The hosted `service` job builds the archive from its checkout, verifies the checksum and revision, checks for a production Composer installation, then runs the migration CLI, HTTP and WebSocket services from the extraction. It serves the extracted PWA through Vite preview and compares the served worker with the archived one before running the live browser suite. The separate Compose jobs exercise container builds and nginx. The Debian procedure below adds PHP-FPM, service credentials and separate database roles.

Use `--release` to exercise a trusted, extracted [service bundle](DEPLOYMENT.md#1-build-on-a-trusted-linux-machine) instead of the checkout. The harness requires a revision marker and production-only Composer dependencies. It runs nginx and FPM with the release's templates, PHP code and static assets. Only the test commands after `--` run from the checkout. Use the same commit for both and install the browser dependencies there.

On a private Debian 13 test machine, provision fresh loopback MySQL and Redis instances with the [separate grants and Redis ACL](DEPLOYMENT.md#2-prepare-the-machine). Stop all other listeners on 5173 and other gateways for that database. Load `APP_ENV=test`, `APP_ORIGIN=http://127.0.0.1:5173`, `SOCKET_LISTEN=127.0.0.1:8790`, the local MySQL host, port and database, and the authenticated `REDIS_URL`. Keep `release` set to the absolute path of the verified extraction in each terminal. Keep secrets out of shell history. Use the migration login for these two commands only.

```sh
php "$release/backend/bin/migrate.php"
php "$release/backend/bin/migrate.php"
```

Switch `MYSQL_USER` and `MYSQL_PASSWORD` to the application user with only SELECT, INSERT, UPDATE and DELETE. Check the cleanup dry run and start one gateway in the foreground with a temporary writable directory.

```sh
php "$release/backend/bin/prune.php" --dry-run
export RUNTIME_DIRECTORY="$(mktemp -d)"
php "$release/backend/bin/realtime.php" start
```

From the checkout in a second terminal with the same application credentials and local test settings, run the following. The FPM pool receives temporary credential files. The browser test command does not inherit the database password or Redis URL. This combination uses the full eight-registration allowance.

```sh
./scripts/verify-debian --release "$release" -- bash -ec 'cd web && YR_TEST_PWA=1 npm run test:e2e'
```

Stop the gateway with Ctrl+C. Discard its test directory and the disposable data using your normal environment cleanup process. The harness makes no changes to system units. It does not exercise public TLS, a booted systemd host or production backups.

### HTTPS and secure WebSockets on Debian

This optional check uses the real TLS listener and the same nginx, PHP-FPM, web assets and gateway as the previous check. Start a **separate disposable stack** or stop the HTTP test first. Set `APP_ENV=test` and `APP_ORIGIN=https://127.0.0.1:5173` for **both** terminals before starting the gateway. Keep the application database login, the loopback socket listener and `release` as above. The TLS harness needs a running gateway.

Set `fixture` to an absolute directory outside the checkout containing an existing, self-contained **test** certificate in `cert.pem` and the matching `key.pem`. Use a valid IP subject alternative name for `127.0.0.1`. For example, the isolated review used the public localhost fixture from the Go 1.24 standard library's `net/http/internal/testcert` test data. That key is public. Use only synthetic data. Never load a test fixture into machine or personal trust settings, use a real server's key here or use these files for hosting.

Build the desktop beforehand. Run the transport check as an ordinary user. The child receives the exact `YR_TEST_ORIGIN` and the .NET command uses the test certificate for this invocation only. The harness verifies host rejection, HSTS, cookie attributes, origin checks and WebSocket upgrade over a verified HTTPS connection. It also checks the guest CSP. Every run clears its temporary services and profile.

```sh
./scripts/verify-debian --release "$release" --tls-fixture "$fixture" -- \
  env SSL_CERT_FILE="$fixture/cert.pem" dotnet test desktop/YoursRemotely.Tests --no-build --no-restore
```

For the optional Chromium checks install `libnss3-tools` and use the Linux browser and tray dependencies above. The harness gives only the test browser a fresh home with an NSS peer entry. It also supplies `NODE_EXTRA_CA_CERTS` for the local Playwright API and socket clients. Certificate and hostname verification stay enabled. Keep these environment variables scoped to the test process.

```sh
YR_TEST_TLS_CHROMIUM=1 ./scripts/verify-debian --release "$release" --tls-fixture "$fixture" -- \
  env SSL_CERT_FILE="$fixture/cert.pem" ./scripts/verify-tray
```

The two commands above consume five registrations in total, or six with the optional native mail case. To repeat the concurrent withdrawal test over HTTPS and WSS, run the following command using the same test fixture. It consumes two further registrations.

```sh
./scripts/verify-debian --release "$release" --tls-fixture "$fixture" -- \
  env NODE_EXTRA_CA_CERTS="$fixture/cert.pem" node --test tests/pilot.mjs
```

The following full browser suite needs a fresh test stack or a new registration window. It consumes all eight registrations including the harness check. To exercise verification and password reset, run the private test mail worker as described [above](#isolated-services-and-a-fast-development-loop) and export the same absolute `YR_MAILBOX` directory in the browser test shell. The browser test requires its own `APP_ENV=test` when the mailbox is present. Setting it on the PHP worker alone will cause the test to refuse access.

```sh
APP_ENV=test YR_TEST_TLS_CHROMIUM=1 ./scripts/verify-debian --release "$release" --tls-fixture "$fixture" -- \
  bash -ec 'cd web && YR_TEST_PWA=1 node node_modules/@playwright/test/cli.js test'
```

Stop the gateway and discard the isolated data as in the HTTP check. This verifies the loopback path only. Check the real DNS name, trusted certificate chain, renewal, HTTP redirect, public response headers and WebSocket support on an approved staging host.

## Live guest and tray acceptance

The Linux harness needs a Debug build of `desktop/YoursRemotely.Desktop` for `net10.0`, the installed web dependencies and a working browser. Set `YR_BUILD_CONFIGURATION=Release` when testing a Release build. Use Xvfb, xauth, xdotool, xfwm4, xfce4-panel with a StatusNotifier plugin, dbus-x11, gdbus, ImageMagick, Tesseract with English data and the normal Linux Avalonia runtime libraries. Offline playback also needs PulseAudio, pactl and libpulse-simple. [CI](../.github/workflows/ci.yml) records the package list for a hosted Ubuntu runner.

The wrapper creates a disposable 1366×850 X11 display, D-Bus session, panel, preferences and browser profile. Offline audio uses a private virtual sink. Use the wrapper, never point the driver at your desktop. The live test uses a loopback-only TCP relay for the device so it can cut and restore connectivity without terminating unrelated processes. The relay passes traffic unchanged.

Perform the same eleven steps by hand on Windows. Use one synthetic owner, a new enrolled device, a short reusable Message-only link and a guest browser without any owner session.

| Step | Action | Pass condition |
| --- | --- | --- |
| 1 | Register in the web app. | The named owner is signed in. No devices or grants exist. |
| 2 | Sign in to the desktop with only the handle and password. | Both clients show a connected computer with an automatic name and no permissions. There is no environment, server or permission picker. |
| 3 | After sign-in, open **Permissions**, select Message and save. Create the scoped Open Link. | Enabling a type grants nobody access by itself. The form explains automatic delivery. A complete URL is shown once with the selected scope and limits. |
| 4 | Click **X**. | The main window vanishes. The icon and receiver remain reachable. The web device stays online. |
| 5 | Open the URL in the private browser. | No registration or installation. The fragment disappears. Only Message is offered. |
| 6 | Send a message with an unambiguous synthetic phrase. | It appears automatically on a translucent, borderless surface. The dashboard stays hidden. The browser reports the active interaction. There is no approval prompt. |
| 7 | Open Playground and check the message source and time left. Stop its row, then send another message. | Only the first request is cancelled. The new effect starts under the same grant. Stop all and Emergency stop are reachable. |
| 8 | Revoke the link while the request is executing. Repeat with another link and tray **Emergency stop**. | The relevant windows close and work is cancelled. Emergency also pauses the account and suspends links after service confirmation. |
| 9 | Try the old guest session and URL again. | The old session cannot submit. A revoked URL is permanently invalid. The harness independently checks HTTP 410 for an ended visit. |
| 10 | Double-click the icon. | The original dashboard returns. The process count is one. No cancelled interaction reopens. |
| 11 | Choose **Exit application**. | Windows, process, tray icon and live presence disappear. No pending action resumes on relaunch. |

The Linux native test also checks minimize and second launch, a connection cut mid-invitation, automatic reconnect without replay, three distinct on-screen windows and a second offline Stop. It reads the local-only notice, then checks that reconnection delivers the pending account-wide pause and suspension and clears the notice.

The [Windows package workflow](WINDOWS.md#hosted-windows-service-check) uses an installed copy, Chrome and Windows UI Automation on a disposable hosted worker. It shares the Linux test's loopback device relay. Its two live transport tests and the guest journey use four registrations on a fresh isolated stack, including native registration from a Friend Link. The Windows test checks revocation, a connection cut during execution and the invitation's Stop button. It verifies shell registration and restores the dashboard by second launch. Check the tray gestures separately on both client editions. Never run the installer harness on a personal workstation.

## Windows 10 and 11 acceptance

Before installing, expand the Actions download and run `Get-FileHash .\*-setup.exe -Algorithm SHA256` in the extraction folder. Compare with the **Yours Remotely for Windows x64** table on the matching run. The inner portable ZIP has its own row and is rebuilt on CI to check repeatability.

Use separate, fully patched x64 machines under a standard account. Include an eligible supported Windows 10 installation. Use [the Windows build guide](WINDOWS.md) to create and check the package. Record the OS build, display scale, locale, app commit, package hash, test device type, observed result and any failures. Use no production data. Each empty box is a remaining manual verification, even when CI covers part of it.

| Acceptance criterion | Windows 10 | Windows 11 |
| --- | :---: | :---: |
| Install per user without elevation. Check the icon, version, Start menu and default-on sign-in checkbox in both installer languages. Cancel and repeat with the checkbox cleared. | ☐ | ☐ |
| Find exactly one tray icon, including overflow. Check offline, connecting, connected, active and paused indications and localized tooltips. | ☐ | ☐ |
| Verify Open application, status, Pause/Resume, Enable/Disable Open Links, Emergency stop, Settings and Exit application. | ☐ | ☐ |
| Confirm the emergency shortcut starts disabled. In Settings choose Ctrl+Alt+Shift+F8. With notifications off, start an authorized interaction, minimize the dashboard and focus another app. Press the combination once. Verify immediate cancellation and persistent Stop, including offline. Switch to F9 or F10, confirm the prior combination is free and disable it. Check collision feedback and availability after Exit. | ☐ | ☐ |
| Minimize to tray, then restore by double-click and by Open. Verify that X normally hides and optional close-to-exit terminates. | ☐ | ☐ |
| Complete steps 1–11 above with the real browser and service. Check automatic execution while hidden, cancellation from Playground and real message content. | ☐ | ☐ |
| Register in the app, then sign in on a second desktop using the same account. Repeat from a web-created account. Confirm distinct editable default names, no permission questions and no enabled types. Change a single desktop's permissions after sign-in. Verify the other computer is unchanged. | ☐ | ☐ |
| Select a target computer by name. Switch that computer between Online, Away, Do not disturb and Offline in the app and tray. Confirm authorized delivery in the first two states, cancellation and no new starts in the last two. Return to Online and verify no replay. Revoke that desktop remotely during delivery and check the other one remains available. | ☐ | ☐ |
| Accept a friend invitation and join a group. Check that neither enables delivery. Apply a preset to one friend, selected group members and an Open Link, then edit the preset. Confirm the grants keep their original limits and a later group member has no access. Withdraw one grant during execution and verify independent access is unaffected. | ☐ | ☐ |
| Launch a second copy while hidden and visible. Verify one receiver, one icon and restoration of the existing window. | ☐ | ☐ |
| In Edge, Chrome and Firefox open a Friend Link, Group Link and Open Link. Stay in the browser, decline the external protocol prompt, try again with no installed handler and then use the installed app cold, minimized and already open. Verify one window, preserved guest PIN gate, expiry, no implicit acceptance or permission changes, cancellation on either surface and no surviving owned protocol registration after uninstall. | ☐ | ☐ |
| Exercise tray pause, resume, link suspension and emergency during several requests and a flow delay. Verify cancellation and no replay after enabling access. | ☐ | ☐ |
| Interrupt the network while hidden, including an active request. Verify reconnect indication, loss of prior work and automatic recovery. Test local Stop offline and its later service confirmation. | ☐ | ☐ |
| Disconnect during authorization checks and try delayed completion. Suspend and resume Windows past a deadline. Verify no expired action starts or returns. | ☐ | ☐ |
| Restart Explorer. The receiver must remain reachable through a re-registered icon or the restored window. Test taskbar auto-hide and unplug a second display while the window is hidden. Restore and check that Stop and Exit remain in view. | ☐ | ☐ |
| At **each** of 100%, 125%, 150%, 175% and 200% display scaling, check login, registration, dashboard, Settings, Permissions, sharing and confirmation panels, a Message, quiz and Overlay. In English and Polish verify sharp text and icons, reachable buttons, scrollable content, compact layout, Tab order, Escape, Narrator and visible Stop. | ☐ | ☐ |
| Place monitors at 100% and 175% or 200% side by side, with the secondary left of or above the primary. Move the dashboard in both directions. Start effects on each display. Verify correct scaling and placement without dragging an effect. Minimize to tray, restore, exit, reopen and check size and position. Repeat maximized, then disconnect the secondary while hidden and while closed. Verify the entire restored window fits the available working area. | ☐ | ☐ |
| In Playground start a message in each of the nine positions. Check the glass style, all three gradients and a long Polish message. Ordinary effects have no application border, resizing, chrome, drag handle or close button. Escape and Alt+F4 on the typing challenge leave it running. | ☐ | ☐ |
| In the Playground change a number, verify one focus frame around the value and both arrows, then test the arrows in dark and light mode. Repeat in a send form. | ☐ | ☐ |
| Run a note, emoji and clock together. Confirm the list, individual Stop, Stop all and ability to run another preview. Stop during playback, check all three clips without popups and confirm no sound plays after Stop. | ☐ | ☐ |
| Use a synthetic PNG with transparency and an orientation-tagged JPEG. Check the preview and opacity at 5%, 30% and 70%. Verify the watermark and both emoji animations pass clicks to a test application, leave tray controls accessible and disappear on expiry, withdrawal and emergency stop. | ☐ | ☐ |
| Tap through a full challenge on each display. Confirm a single moving button stays on-screen. Complete a typing phrase, test an incorrect phrase, a short deadline and the ten-minute safety ceiling. | ☐ | ☐ |
| Test Keyboard mess with Polish and English letters, digits, spaces, line breaks and punctuation in the practice field. Verify unrelated form controls, password fields, other applications and shortcuts remain unchanged. Stop clears the practice field. | ☐ | ☐ |
| Use an approved HTTPS test site with Open tab. Check the selected default browser, single handoff, device cooldown and no replay after reconnect. A handed-off tab stays under browser control. Test removal of the permission before delivery. | ☐ | ☐ |
| With Follow system selected, switch Windows between dark and light while editing and during an active preview. Verify immediate colors and contrast, preserved fields, focus and countdown. Check manual light and dark overrides, all accent choices and reduced motion. | ☐ | ☐ |
| Enable native notifications, mute one type, disable all ordinary notices, then try Windows notification suppression. Verify allowed work still starts, with no private message content in balloons. The tray icon, safety state and emergency controls remain accessible. Confirm the three clips at a safe volume and cancel playback. | ☐ | ☐ |
| Install once with defaults, then sign out of Windows and back in. Check tray startup, reconnection, persistent Stop and no replay. Disable startup in Settings, reinstall over the app and check that a fresh Windows sign-in leaves it off. Repeat enabled and with installer opt-out on a clean profile. Test manual start minimized separately. | ☐ | ☐ |
| Check default DPAPI restore and memory-only opt-out across restart and in-place reinstall. A changed origin, invalid stored credential or revocation must fail safely. | ☐ | ☐ |
| Only on a disposable test profile, stop and exit with sign-in remembered. Remove the `safety.paused` field from `%LOCALAPPDATA%\YoursRemotely\preferences.json` without copying or logging the file. Start with `--startup`. Expect a visible warning, local pause, links off and no connection. Remove the old device from web Settings. | ☐ | ☐ |
| Explicit Exit while receiving stops audio, closes active windows and ends the process. Verify network presence clears and no automatic restart occurs. | ☐ | ☐ |
| Uninstall and verify the per-user files and startup entry are removed. Check portable removal separately. Revoke a retained device in web Settings. | ☐ | ☐ |

The [hosted Windows job](WINDOWS.md#hosted-windows-service-check) tests setup, launch, close behavior, single-instance handoff, visible Stop, Pause and Exit in a compact window, offline Stop and resume, individual Stop and Stop all controls in Playground, a deliberately blocked settings save with local Stop and automatic retry, optional startup registration and removal, accessible Exit and uninstall on an ephemeral runner. With a taskbar it also checks close-to-tray, minimize restoration, start minimized and close-to-exit. The test asks the public shell API for the first WinForms notification icon on the receiver's own UI thread and checks its rectangle after close, minimize and Exit. It uses simulated notification callbacks to restore and open the receiver's menu, then invokes real menu items offline and with a live guest.

The live Windows test toggles session persistence off and on, confirms Stop, exits and resumes the account in a browser. The same device must reconnect after relaunch and deny new delivery until explicit local resume. Removing that device must clear the saved sign-in. A further relaunch must show the enrollment form with the local veto intact.

The offline test looks for the notification area item through UI Automation while the receiver starts hidden. When available, it invokes the standard Explorer overflow button. An exposed item must disappear on exit. If Explorer hides the item or the overflow cannot be reopened, the script reports the missing evidence. Registration and simulated callbacks cannot establish that a person can see and operate the icon. Startup registration does not exercise a real sign-out and sign-in. Use the matrix above for those checks. Record each failure with a minimal synthetic reproduction and retest after fixes.
