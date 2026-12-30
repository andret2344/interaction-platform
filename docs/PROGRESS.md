# Engineering checkpoint

The objective is to deliver Yours Remotely in English and Polish, including a Windows tray receiver, browser control surface and anonymous Open Links, real service, safety controls, flows and repeatable verification. See PRODUCT.md.

Branch `develop/interaction-platform` from `a6bbb8d`. Use `git log -1 --oneline` for the latest checkpoint. Never merge directly to main.

## Current review status

**Yours Remotely 0.3.0** · tested Windows review build from `3eb9927`. The [installed Windows run](https://github.com/andret2344/interaction-platform/actions/runs/52756182826) passed, including startup, reinstalls, the live guest journey, revocation after restart and removal. These are unsigned loopback review packages. No public release or service has been deployed.

* [Windows setup EXE, portable ZIP and both checksums](https://github.com/andret2344/interaction-platform/actions/runs/52756182826/artifacts/18243677569) and the [matching service bundle](https://github.com/andret2344/interaction-platform/actions/runs/52756182829/artifacts/18243670827) are Actions downloads retained until 6 January 2027. Sign in to GitHub to download. See [how to prepare future builds](WINDOWS.md#prepare-a-draft-release) and the [manual Windows checklist](TESTING.md#windows-10-and-11-acceptance).
* Setup EXE SHA-256 from the runner is `3a5797c9cb3e2306591e3e2507bcda74c23294d976a6932c0310128ad65b7a26`.
* Portable ZIP SHA-256 from both builds is `c4951998cb6b5b59552136f91103f68753fd7ee872e6404db76ccddb6b2a4a29`.
* Service archive SHA-256 from the service job is `dd77b0969db4273d635eadbbc9fbcf4d9d1c24b111303b511a8abe68fc186301`. These hashes apply to files inside the Actions downloads.

The [platform checks for `2d7c8c7`](https://github.com/andret2344/interaction-platform/actions/runs/52758499096) passed all six jobs. This revision includes the new release workflow and a browser deadline fix. Its desktop source and installer inputs are unchanged. The [updated service bundle](https://github.com/andret2344/interaction-platform/actions/runs/52758499096/artifacts/18243403501) has the same service contract. The local and hosted service builds produced SHA-256 `c6ee78b2a750cdb40944b1dd9f5cca987d7376f66f6e45f2b4de335875d06dbc`.

## 0.2.1 review history

**Yours Remotely 0.2.1** was built from `28c7876`. The two Windows and six platform jobs passed. The repository and branch keep their existing names. No public service has been deployed.

* [Windows x64 installer and portable ZIP](https://github.com/andret2344/interaction-platform/actions/runs/52356926469/artifacts/18077495240) · [installer and ZIP checksums](https://github.com/andret2344/interaction-platform/actions/runs/52356926469) · [setup and rebuilding](WINDOWS.md)
* [Matching Debian service](https://github.com/andret2344/interaction-platform/actions/runs/52356926388/artifacts/18074884176) · [platform checks](https://github.com/andret2344/interaction-platform/actions/runs/52356926388) · [local Compose setup](../README.md#start-the-local-service)
* [Illustrated walkthrough](WALKTHROUGH.md) · [Windows 10 and 11 manual checks](TESTING.md#windows-10-and-11-acceptance) · see entry 127 below for details. Entries 94–122 cover the centralized service iteration before this rename.

Downloads require repository access and expire on 4 January 2027 UTC. The unsigned installer uses the local review service. Exit and uninstall any 0.2.0 or earlier test installation first. Register or sign in without choosing permissions. A new computer starts with no allowed interactions. Open **Permissions** to choose what it can receive, then grant access to specific people or create an Open Link. Authorized interactions start automatically.

## 0.2.0 review history

The 0.2.0 review build is `113a218`. The centralized service iteration starts at entry 94. Registration and login ask for no permissions. The desktop starts with no allowed types. Open **Permissions** after sign-in, choose what this computer can receive and share access separately. Within an active grant, interactions start automatically. No service has been deployed.

* [Windows installer and portable ZIP](https://github.com/andret2344/interaction-platform/actions/runs/52300652783/artifacts/18051458362) and [hosted checksums](https://github.com/andret2344/interaction-platform/actions/runs/52300652783). This is an unsigned local review build. [Windows instructions](WINDOWS.md) cover rebuilding it after the seven-day retention window.
* [Checked service bundle](https://github.com/andret2344/interaction-platform/actions/runs/52300652762/artifacts/18052052318) and [six platform jobs](https://github.com/andret2344/interaction-platform/actions/runs/52300652762). See the [walkthrough](WALKTHROUGH.md), [remaining manual checks](TESTING.md#windows-10-and-11-acceptance) and entry 122 below. Evidence from entries 1–93 belongs to the previous iteration.

## 0.1.0 review history

The latest numbered entry at the end of this file supersedes earlier to-do lists. Run `git status -sb` and `git log -1 --format='%H %s'` to identify the checkout. The hash of the preceding revision under each entry makes the record verifiable without embedding a commit's own hash in its contents.

| Scope | Implementation and evidence |
| --- | --- |
| Service and storage | Implemented and exercised with PHP 8.4, MySQL 8.4 and Redis 7. Accounts, browser and device sessions, directional permissions, Open Links, lifecycle checks, socket generations, safety revisions, groups, rewards, bounded flows, history and retention have live and negative tests. The single-gateway limit is deliberate. See [decisions](DECISIONS.md) and [threats](THREAT_MODEL.md). |
| Desktop and guest journey | The complete [11-step scenario](TESTING.md#live-guest-and-tray-acceptance) passed with an actual Avalonia receiver and a separate guest browser using the live service on Linux. Also exercised offline Stop, reconnect without replay, multiple requests, Playground and all 13 modules. |
| Windows | The installed receiver passed the [live guest test](WINDOWS.md#hosted-windows-service-check) on Windows Server 2025 in [run 52082429839](https://github.com/andret2344/interaction-platform/actions/runs/52082429839). Verified consent, partial and full withdrawal, decline, reconnection, link toggles, Stop during execution, restore, Exit and removal. Relaunch with DPAPI restored the same device and kept the local veto after account resume. Revocation cleared the credential. Also checked icon loss, startup preferences, file contention and previews. Simulated shell callbacks exercised the installed menu and double-click handler. Explorer did not expose its visual icon item through UI Automation. Physical gestures and Windows 10 and 11 acceptance remain open. |
| Web | Bilingual, responsive member and guest interfaces, owner controls, activity, points and a visual editor with validation, preview and execution. Chromium passed the full web suite. Firefox and WebKit passed the guest, safety, flow and PWA cases, including selected axe checks. Human accessibility, real mobile browsers and native Polish review remain open. |
| Packaging | Unsigned Windows x64 portable ZIP and per-user Inno Setup workflow. Production-dependency service archive exercised on Debian loopback with isolated data, credential files, separate migration privileges, nginx and PHP-FPM. No external deployment, release publication, license selection or signing. |

**Next checks.** Start with the [local setup](../README.md#start-the-local-service), [walkthrough](WALKTHROUGH.md) and [Windows matrix](TESTING.md#windows-10-and-11-acceptance). Record results on actual Windows 10 and 11, including tray gestures, notifications, audio, login, scaling and network loss. Before a pilot, complete independent security, accessibility and language review, then test TLS, systemd startup, load, encrypted backup, restore and rollback on an approved host. The owner must decide licensing and signing before distribution. See the [roadmap](ROADMAP.md). Payment handling and subscription restrictions are intentionally excluded.

**Environment.** Docker Compose 2.40+ with Linux containers runs the service. The desktop builds with .NET 10. Native service work uses PHP 8.4, Composer 2, Node 24, MySQL 8.4, Redis 7 and Python 3.11+. [Testing](TESTING.md) lists extensions, private displays and isolated stacks. Cloud-specific scratch paths mentioned below are historical and are not dependencies of the repository.

## 01 · Design and threat model

* Completed initial repository inspection, product scope, trust boundaries, threat register and decisions. No application code existed at baseline. No sensitive component predates the threat review.
* Verified `git ls-remote origin HEAD`, `dotnet --info` (10.0.405), `php -v` (8.4.27), `composer --version` (2.11.4), Node 24, Docker 29 / Compose 2.40. MySQL 8.4 and Redis 7 images pulled. No application tests yet.
* Environment: Debian 13, two CPU cores, 8 GiB memory, limited overlay storage. Local tool environment for this Cloud machine only: `source /workspace/scratch/env`. PHP CLI and .NET installed under scratch. Rootless Docker uses VFS. Pulling a separate Debian PHP image exhausted temporary layer storage. Prefer local PHP and containers for data services in this machine.
* Unimplemented: service, clients, contracts, tests, CI and release verification. No known application defects yet. Security controls are design requirements pending implementation.
* Next: establish locked dependency sets and development/CI infrastructure. Implement account and device authentication, live authorization, tray lifecycle and the guest vertical slice, then finish the wider feature set and verification. Update this document at each milestone.

## 02 · Toolchains, dependencies and infrastructure

Previous checkpoint `138d52e`.

* Pushed the design checkpoint to the dedicated GitHub branch. Added locked PHP, .NET and Vue dependencies, CI restore jobs and Compose definitions. Added per-checkout secret generation. No production credentials.
* Verified `composer validate --no-check-publish` (intentional missing-license warning), `composer update`, `npm install`, `npm audit` (0), `dotnet restore --locked-mode`, `dotnet package list --vulnerable --include-transitive` (none reported) and `docker compose config --quiet`. Standalone `composer audit` returned a registry HTTP 403. Do not treat this as a clean audit.
* MySQL 8.4.13 responds to authenticated queries on port 33306 and Redis responds to Predis PING on port 36379. The VFS driver multiplies layer storage. On this host MySQL runs from the official image's extracted binaries (`/workspace/scratch/mysql/start`) and Redis via `docker compose up -d cache`. Source `/workspace/scratch/env` and use `run_dotnet` here for a writable user home. Load ignored dev configuration with `set -a; source .env; set +a`.
* Not yet verified: complete image builds, application behavior, CI or Windows. Next implement schema, service, contracts and negative tests.

## 03 · Accounts, consent state and service foundation

Previous checkpoint `9857b85`.

* Added MySQL migrations with checksums and a migration lock, Symfony HTTP kernel, public and authenticated endpoints, account/profile/deletion, sessions, named devices, scoped credentials, Argon2id, Redis limits, one-use socket tickets and safety cancellation primitives. Added the bilingual v1 catalog and strict server validator for 13 interaction types.
* Ran `php backend/bin/migrate.php` twice on development DB, then independently on interactions_test. A live PHP HTTP smoke test registered and removed a synthetic account, enrolled a desktop, checked member denial for device credentials, issued a ticket, stopped and checked old-session rejection. The service is running locally on 127.0.0.1:8789. No application deployment.
* `source /workspace/scratch/env; source /workspace/scratch/testenv; cd backend; composer test`: 6 tests, 192 assertions passed. `composer analyse -- --no-progress`: clean. Initial test discovery included an abstract helper and failed on warning. Renamed it and reran successfully. CI now runs the same service checks.
* Still missing live authorization, socket worker, clients, links, flows, friends, rewards, deployment documentation and platform checks. Safety methods are implemented, pending end-to-end testing during active work. Next implement link exchange, recipient policy, interaction state transitions, socket heartbeats and delivery.

## 04 · Open Links and live service

Previous checkpoint `c076e98`.

* Implemented scoped single-use and reusable links, PINs, guest session exchange, visits, expiry, suspension and revocation. Added request validation, per-recipient concurrency, locked usage accounting, server state transitions, scrubbed history and a Workerman socket gateway with one-use tickets, acks, generation leases and fail-closed disconnects. `GET /api/v1/health` returned HTTP 200.
* `composer test` on isolated services: 11 tests / 412 assertions. `composer analyse -- --no-progress` clean. `node --test tests/realtime.mjs` passed against real PHP, MySQL and Redis on ports 8789/8790, then repeated using `TEST_API=http://127.0.0.1:8793/api/v1` with four PHP HTTP workers. Verified anonymous access, member and desktop sockets, ticket replay, revocation mid-execution, one success in three concurrent submissions, disconnect, new generation and emergency stop without replay.
* Remaining: actual C# receiver/tray and Vue UI, friends and groups, rewards management, flows, retention, docs and release verification. Socket test clients are protocol drivers. They do not prove native window behavior. Next implement a separately validated .NET receiver and Windows-first Avalonia lifecycle, then the guest and member browser experience.

## 05 · Desktop transport and consent engine

Previous checkpoint `2b4a633`.

* Implemented a typed .NET client with independent schema, scoped grant, generation, replay, state and deadline checks. Local gate drops in-flight work synchronously. Added retry/backoff, watchdog, pending safety changes and a platform-neutral transport boundary. Shared original SVG branding builds into Windows, tray and web icons via `cd web && npm run icons`.
* `dotnet build Interaction.Core` clean. `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test Interaction.Tests`: 11 passed including the real Vue proxy / HTTP / WebSocket / C# device client / guest transaction test. Two delayed-acceptance tests prove Stop and dismissal win. Initial live run exposed an HTTP 502 on chunked DELETE from .NET through Vite. Fixed client serialization to send explicit length, removed the synthetic account and reran successfully.
* Linux and Windows Avalonia target dependencies restored. UI and system tray are next. No native acceptance claim yet. Keep Linux probes on an isolated display and Windows shell checks separate. Real development servers use 8789 HTTP, 8790 WS, 5173 Vite and optional four-worker 8793.

## 06 · Native receiver and tray lifecycle

Previous checkpoint `c84b36f`.

* Implemented Avalonia onboarding, controls, permission editor, settings, dashboard, Safety Center, offline Playground and the shared native renderer for all 13 types. Windows adapter includes tray menu, double-click, balloon notifications, DPAPI and opt-in per-user startup. Linux uses Avalonia 12 tray and libnotify. No auto-start by default.
* `dotnet build Interaction.Desktop --no-restore -f net10.0` and `-f net10.0-windows` both succeeded without warnings. Linux native checks used a dedicated Xvfb 1366×850 display with Xfce and D-Bus (local `/workspace/scratch/ui/env`). Verified visible icon and menu, close/minimize to tray, actual double click restoration, second launch restores one instance, explicit Exit, start minimized, close-to-exit setting, Polish dark settings, local message preview and Escape. Initial tests found missing TrayIcon.SetIcons and per-POSIX-session duplicate launches. Both fixed and retested.
* Real development host and native receiver: a synthetic account enrolled, allowed two kinds, closed to tray, received a scoped anonymous request, accepted and displayed it. Revocation cleared the window and further guest submission returned 410. Tray stop cancelled a second request, paused the account and suspended links. Stopping and restarting Workerman while hidden cancelled another request, changed status to Reconnecting, recovered without replay. Exit removed icon and process. API driver supplied guest requests in this test, full browser test still due.
* Not verified: Windows shell behavior or installation, Linux or Windows audio output, native notifications in an actual logged-in shell, every renderer path. Remaining product work includes web client and browser guest, connections, groups, flows, rewards, security review, comprehensive docs, CI and Windows packaging. Next implement web vertical slice then exercise browser → service → native tray end-to-end.

## 07 · Browser panel, account controls and real tray acceptance

Previous checkpoint `3232ec1`.

* Implemented bilingual Vue owner and guest applications, enrollment guide, safety controls, account/session/device management, Open Link controls and history, 13 typed interaction forms, authenticated streams and PWA installation with an allowlisted offline shell. Every restricted API response stays out of the service worker cache. CI now runs browser checks against the service.
* In web, `npm run build` succeeded, `npm test` passed 3 tests and `IP_TEST_PWA=1 npm run test:e2e` passed 3 Chromium tests against `npm run preview`. Covered real owner registration, login and session revocation, mobile PIN and link panel, modified payload rejection, cancel, decision, revocation during execution, guest session invalidation, dark/light and Polish layouts, axe checks and offline behavior. Fixed a language button accessible name and a theme-transition contrast issue. Unit pool ordering now matches the contract. In backend, `composer analyse -- --no-progress` clean, `composer test` 11 tests / 412 assertions.
* The complete 11-step MVP acceptance passed on Linux with `./scripts/verify-tray` against Vite, Workerman, MySQL and Redis. An independent Playwright browser registered an account, X11 drove the real Avalonia onboarding, a browser created the scoped link, X hid the main window, a fresh anonymous browser made a request, a click accepted it and Tesseract verified the actual text on screen. Revocation closed the native window and guest, blocked another request with 410, then double-click restored the main window and tray Exit terminated the process and disconnected the device. Initial title matching failed on a Unicode separator, corrected the X11 locator and reran. No stored credentials or screenshots in Git.
* Remaining: Windows shell and installer validation, connections, groups, rewards management, flows, retention, docs, deployment, full CI and final security review. Next implement connection and group authorization with invitation, block, expiry, revocation and fan-out tests. Current test frontend at 5173 serves the production build. Restart Vite dev mode before editing. Local registration limit is 8 per 10 minutes per source IP.

## 08 · Directional grants and private groups

Previous checkpoint `33823ee`.

* Implemented member invitations and responses, block and unblock, per-device permission expiry, replacement and withdrawal, presence for accepted friends, private groups and atomic sends to up to five recipients. Rechecked membership after locking participants in order. Grants never follow reconnection to a removed friend. Limited private group submissions to three batches per minute in addition to the shared recipient and sender limits.
* In backend on the isolated MySQL/Redis configuration, `composer test -- --filter ConnectionTest` passed 3 tests with 267 assertions. Full `composer test` passed 14 tests / 679 assertions and `composer analyse -- --no-progress` was clean. Restarted Workerman. Current Open Links now sort ahead of historical links so a high-volume owner can still revoke them.
* Next implement the Vue connections and interaction views, including per-person devices in group sends and blocking from Safety Center. Then complete rewards, flows, docs, deployment and security and platform validation. No Windows shell acceptance has been run.

## 09 · Connections and sending in the web app

Previous checkpoint `e034c27`.

* Added responsive people, private groups and incoming/outgoing permission controls, blocking in Safety Center, a single and group request composer with device selection, shared available types and cancellation. Device names are disclosed only on explicit grant. Group members cannot see the list.
* `cd web && npm run build` and `npm run typecheck` passed. `npm run test:e2e -- e2e/friends.spec.ts` passed in Chromium with two accounts, a real WebSocket device driver, one phone-sized context and one desktop. Covered invite, accept, grant, presence, private group selection, request delivery, block mid-request, unblock without restoring access, and axe checks. Corrected the test's secondary context and ambiguous recipient locator before the successful run.
* Next implement private opt-in rewards and auditable claims, then the versioned flow editor and runner, broader hardening, CI and release docs. Native Linux scenario passed in step 07. Windows and conventional deployment remain unverified.

## 10 · Voluntary rewards

Previous checkpoint `fb46869`.

* Implemented configurable rewards, achievements based on lifetime earnings, positive manual entries, point interaction completion and shared future flow postings, version checks, redemption and a paged ledger. Added the phone and desktop UI in both languages.
* In backend, `composer analyse -- --no-progress` was clean, `composer test` passed 17 tests / 827 assertions including 148 new reward assertions. Covered duplicate claims, opt-out during execution, foreign claims, forged amounts, changed costs, cursors and account deletion. In web, `npm run build`, `npm run typecheck` and `npm run test:e2e -- e2e/rewards.spec.ts` passed. Exercised opt-in, two redemptions, a non-spending achievement and accessibility on a 360px viewport.
* No flow execution claim yet. Next build the v1 graph contract and bounded worker with recipient and sender cancellation, then visual editing, import, export and live history. Still due broader security review, hardening, release artifacts, Windows CI and manual checklist, deployment, setup and reference documentation.

## 11 · Validated flow definitions, execution and consent

Previous checkpoint `96e0ee7`.

* Implemented v1 graph schema, example scenarios and graph validation, definition management, explicit automation grants, manual and task-completion triggers, delays and randomized delays, decision branches, verified interaction and reward actions, event history and stop by either participant. Serialized each step on both accounts. Retired old generations at worker startup and removed run payloads on termination. .NET independently requires a member flow grant and identifies flow invitations.
* Ran `php backend/bin/migrate.php` on development and twice on test. `node scripts/flow-schema.mjs` generated the structural schema. Python jsonschema Draft 2020-12 validated the schema and all three examples. `composer test -- --filter "FlowTest|GraphTest"` passed 7 tests / 413 assertions. Full `composer test` passed 24 / 1240 and PHPStan was clean. These scheduler tests adjust the next wake time, without bypassing authority or decision checks. Both .NET target builds passed with zero warnings and 12 .NET tests including live HTTP/WS and automated grant rejection passed.
* Current worker restarted on 8790. Remaining: visual flow editor, import/export UI and elapsed-time browser tests, security and retention review, broader QA, infrastructure, production guides, OpenAPI and Windows packaging. Next implement the Vue Flow canvas, keyboard controls, settings, run and history surfaces and exercise against Workerman.

## 12 · Visual flow editing and live history

Previous checkpoint `e9614fb`.

* Implemented a lazy-loaded Vue Flow canvas, keyboard controls, settings, ports, rearrangement, undo/redo, template library, validation, import/export, revision-aware saves, grant selection and live history and stop controls for both participants. Narrow screens transform the same stored graph vertically. The initial phone layout was difficult to read and axe flagged generic handle labels. Fixed these, preserved attribution and retested both layouts.
* In web, `npm run build` and `npm run typecheck` passed, `npm test` passed 7 tests. `npm run test:e2e -- e2e/flows.spec.ts` passed in Chromium with two accounts, a WebSocket test receiver and the real Workerman scheduler (26 s). Covered keyboard and pointer moves, saves, edit, export and import, cycle rejection, quiz branch, manual task trigger, elapsed randomized delay, approved reward, receiving member stop during a fixed delay, deletion and axe checks.
* Next review consent races, session isolation, device settings, recovery, bounded history and retention. Then verify desktop renderers, conventional and container setup, distribution workflows, API specification and final docs and regression suites. Windows shell verification remains outstanding.

## 13 · Safety ordering and session isolation

Previous checkpoint `1a07b1d`.

* Added migration 005, persistent safety revisions, transactional rejection of delayed relaxations, desktop replay protection and a browser session consistency header. The localized web app now unmounts protected views before redirecting on session replacement. Applied the migration to development and isolated test databases and reran it idempotently. Recovered from a Cloud restart by checking the branch against origin, starting scratch/mysql/start, Compose cache, local PHP HTTP workers, Workerman and Vite.
* `TEST_API=http://127.0.0.1:8793/api/v1 node --test tests/realtime.mjs` passed, including denial of stale Resume. The first .NET live test and PHP safety test identified a numeric-string MySQL result. Added explicit integer serialization. Reran `composer analyse -- --no-progress` clean, `composer test` 26 tests / 1305 assertions and `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test Interaction.Tests --no-build` 13 passed following a clean two-target build. In web, `npm run typecheck`, `npm test` (7), `npm run test:e2e -- e2e/guest.spec.ts -g sign-in` passed after fixing an unmounted session's settings form.
* Next restrict browser device permissions to reductions, prevent old grants from regaining privileges, prioritize active records, harden URL handling, add retention and complete desktop and deployment QA. Current machine uses /workspace/scratch/env, ignored .env and /workspace/scratch/testenv for isolated tests. No changes to main, no release, no native Windows acceptance.

## 14 · Durable consent withdrawal and individual guest controls

Previous checkpoint `fdbb230`.

* Device changes are checked against the receiving desktop policy. Browser settings can reduce permissions, never expand them. A reduced scope stays reduced after a new local opt-in. The desktop displays synchronized names and effective permissions. Reductions are applied locally before contacting the service. Rewards opt-out also removes shared point access. Added a sender concurrency bound, active-first histories, bounded current links and explicit removal of an individual guest session.
* Guest entry no longer initializes any account routing, and handles a new link in the same tab. Browser storage is optional. During a failure the test runner printed the fragment of a synthetic link to local diagnostics, invalidated on test cleanup. Switched to a location-only failure reporter and disabled retained browser artifacts. A first blocked-storage test identified an import-time localStorage read by Vue Router devtools. Split guest and member bootstraps and verified the fix.
* `composer analyse -- --no-progress` clean, `composer test` 29 tests / 1516 assertions. `dotnet build Interaction.slnx --no-restore` succeeded for both targets after fixing a syntax error. `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test Interaction.Tests --no-build` 13 passed including stale policy denial, safety versions and live permission expansion. In web, `npm run build`, `npm run typecheck`, `npm test` (7), `npm run test:e2e -- e2e/guest.spec.ts -g 'PIN and mobile'` passed including second-link isolation, individual session end, storage blocked and permanent link narrowing.
* Next implement and verify retention, review real-time recovery and cross-client validation, then broader desktop tests, packaging, infrastructure and reference documentation. On this host the isolated development backend enforces the same registration quotas as other environments. No Windows UI verification yet.

## 15 · Retention and strict payload boundaries

Previous checkpoint `ffa8569`.

* Added restartable retention with a dry run and aggregate-only output. Documented safety, privacy and deletion rules. Enforced object versus list distinctions, strict empty actions and PIN types, visible Unicode content and safe direction controls in API and recipient checks.
* On the isolated test configuration, ran `php backend/bin/prune.php --dry-run` and `--apply` on empty data. RetentionTest verifies populated data, idempotency, expiry, live data preservation and redaction (1 test / 88 assertions). Full `composer test` passed 31 tests / 1620 assertions. `composer analyse -- --no-progress` was clean. `dotnet build Interaction.slnx --no-restore` succeeded for both targets and `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test Interaction.Tests --no-build` passed 14. Restarted Workerman. `TEST_API=http://127.0.0.1:8793/api/v1 node --test tests/realtime.mjs` passed.
* No production service or cleanup job installed. Next verify native preview and approved notification assets, review real-time recovery and scale, finish Windows packaging, infrastructure checks and API and operator documentation. Windows shell checks still need a Windows host.

## 16 · Offline Playground and sound verification

Previous checkpoint `17e479f`.

* Bundled three local, level-limited effects. Removed synthesis. Added strict resource selection, one stream at a time, short Linux buffers, cancellation and confirmed playback before completion. Corrected local privacy hints and constrained larger preview and invitation windows to keep controls visible.
* Ran `./scripts/check-assets` (0.44–1.56 s, peaks below −16 dBFS), `dotnet build Interaction.slnx --no-restore` (both targets, 0 warnings), `npm run typecheck` and `./scripts/verify-tray --playground` twice on an isolated Xfce display and PulseAudio null sink. Verified all 13 example renderers with OCR, challenge and quiz controls, selection and playback of each named clip, playback cancellation, offline Stop persistence and Exit. Fixed a transient X11 search race. `./scripts/verify-tray` passed again against the real browser and backend in 13.3 s including active revocation. CI job prepared, remote execution unverified.
* The Linux virtual output proves software playback and stop, not Windows hardware volume, notifications or tray behavior. Next review device deadline and stale-state handling, socket admission and service scaling. Then finish conventional and container deployment checks, developer and API reference, Windows release build and full regression.

## 17 · Local expiry and enrollment safety

Previous checkpoint `d414a2b`.

* Desktop consent now checks both elapsed time and absolute deadlines during display and before pending decisions can run. Suspended or stale connections require a new generation. Reject repeated wire properties, regressing states and extended same-state deadlines. A stop interrupts reconnect backoff. Preserve a local veto on a new enrollment without transferring commands addressed to another account. Fixed preview pause toggling after credential revocation.
* In desktop, `dotnet build Interaction.slnx --no-restore` succeeded for both targets with 0 warnings. `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test Interaction.Tests --no-build` passed 20 tests, including the live client plus simulated clock rollback, machine suspension, stale acceptance and reenrollment. Clock skew of five seconds or more can shorten or prevent delivery. A disconnected machine cannot guarantee remote stop until confirmed.
* Next bound WebSocket admission, test handshake and acknowledgment failures, measure real-time workloads and reduce polling cost, then ship the deployment, packaging and documentation work. Windows UI verification still outstanding.

## 18 · WebSocket admission, privacy and acknowledgments

Previous checkpoint `901950c`.

* Enforced exact upgrade path and browser origin with standard upgrade headers. Bounded pending handshakes, unauthenticated lifetimes, outstanding frames and acknowledgment age. Reject binary messages and out-of-order acks. Suppressed the dependency's raw decoder diagnostics in the network child. Normalized policy rejection to a JSON error followed by an RFC 6455 close code. The worker parent still records lifecycle changes.
* The first wire checks exposed an abrupt TCP close after an error. Fixed the close handshake and reran `TEST_API=http://127.0.0.1:8793/api/v1 node --test tests/realtime.mjs`: 3 passed. Includes rejected paths, origins, malformed frames, wrong and missing ACK, no early presence, member / device / guest sockets, concurrent one-use submission, revocation and reconnection. In backend, `composer test` passed 34 tests / 1646 assertions and `composer analyse -- --no-progress` was clean. Restarted the worker on 8790.
* Next benchmark state refresh with growing history and improve bounded delivery cost, then finish reference docs, infrastructure, packaging and end-to-end regression. Windows shell checks and independent evaluation under production load are still required.

## 19 · Transactional revisions and bounded live updates

Previous checkpoint `a795540`.

* Added migration 006, per-account activity revisions, post-commit Redis notices, regular reconciliation and protocol documentation. Applied migrations to development and twice to the isolated test database. Redis hints have a four-second TTL and a 1,024-entry cap. No consent decision depends on a hint.
* Ran `php backend/tests/benchmark.php` on an isolated test database before and after the change. With 5,000 synthetic past interactions and 20,000 transitions, member refresh p50 fell from 20.38 to 0.47 ms and p95 from 34.45 to 0.70 ms on this host (30 samples, rollback verified). This is a local microbenchmark, not a production load claim.
* PHPStan clean. `composer test -- --filter RealtimeChangeTest` passed 3 tests / 73 assertions. Full `composer test` passed 37 / 1719 including a deliberate notification failure, rollback and participant isolation. `TEST_API=http://127.0.0.1:8793/api/v1 node --test tests/realtime.mjs` passed 3. Restarted the worker again after the TTL adjustment. In web `npm run test:e2e -- e2e/flows.spec.ts` passed against the live scheduler. No Windows UI acceptance yet.
* Next cross-publish and inspect a Windows build, add per-user packaging and CI, verify deployment paths and conventional service templates, complete the OpenAPI contract and remaining docs, and repeat the real tray and full regression checks.

## 20 · Windows packaging and cross-platform checks

Previous checkpoint `d074c36`.

* On resumption verified AGENTS.md, the log, origin at d074c36, live health and the pending packaging files. Added the win-x64 runtime graph to the lockfiles, a self-contained ZIP builder, English/Polish first-run notes, component notices, a per-user Inno Setup installer definition, Windows smoke workflow and build guide. Pinned CI actions to release commits. No signing certificates, distribution license, release or production deployment.
* GitHub Actions for d074c36 passed service, web and Windows build/tests. The Linux native check failed on a cropped Chime label. Added sound identity in the actual preview and invitation title and asserted the whole window. The revised `./scripts/verify-tray --playground` passed locally for all 13 modules, three sounds, cancellation, offline stop and Exit. Verified `dotnet restore --locked-mode`, two-target build and `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test Interaction.Tests --no-build` (20 passed). `actionlint` v1.7.12 passed both workflows.
* `python3 scripts/package-windows.py` succeeded twice, including after the sound title change. Verified Windows GUI PE32+ x64, self-contained Windows Desktop runtime 10.0.16, native dependencies, ZIP CRC and SHA-256. The ignored unsigned ZIP and sidecar are under artifacts. Windows installer and interactive shell verification pending. Next monitor the pushed workflows, validate both development and deployment paths, complete OpenAPI and documentation and rerun full regression.

## 21 · Development images and hosted smoke checks

Previous checkpoint `8ec4e5f`.

* The remote platform checks for 8ec4e5f passed on GitHub Actions (run 51581071808), including the PHP dependency audit, service, web, Windows desktop builds and Linux offline Playground. The separate Windows workflow 51581071861 built an unsigned per-user setup, installed it on windows-latest, closed the window without ending the process, restored the existing instance on second launch, used Exit and uninstalled. This covers a subset of the Windows checklist. Interactive Explorer, startup login and notifications still require manual verification.
* Restricted the Docker build context, shared a non-root service image, protected WebSocket upgrades and added service health checks. Added an isolated full Compose build, PWA, live .NET and browser-to-tray job to CI. Locally ran `actionlint`, `docker compose config --quiet` and `git diff --check` successfully. Interrupted a stalled Compose dry run on the VFS host. Real image launch and the full new job are pending hosted verification.
* Next follow the new job to completion, test the Debian nginx/PHP-FPM path, provide synthetic data and OpenAPI, finish deployment and verification guides, repeat the regression suites and inspect final artifacts. No release or production deployment.

## 22 · Reproducible native checks

Previous checkpoint `8038e2e`.

* The new job on 8038e2e built the Compose images, ran migrations, confirmed health and pruning, passed the guest and offline PWA checks and all 20 .NET tests including live delivery. The browser-to-tray check then timed out on a fixed-coordinate tray Exit after confirming actual revocation and restoration. The separate Linux test read the Bell label inconsistently. Windows matrix checks were automatically cancelled on Linux failure. The PHP tests passed before a long wait installing the web toolchain.
* Added the built-in module name to local preview titles without exposing remote content. Assert the exact title in addition to the visual card and playback checks. Use keyboard navigation for the selected effect and Exit. Keep Windows CI independent when a Linux step fails.
* Clean `dotnet build Interaction.slnx --no-restore` on both targets, `actionlint`, `npm run build` and `npm run typecheck`. Ran `./scripts/verify-tray --playground` locally through the full catalog, three clips, cancellation and offline stop. `./scripts/verify-tray` passed the 11 steps in 12.6 s. Next confirm repeatability on the hosted runners. Debian templates and experimental checks are in progress.

## 23 · Stable task-trigger status

Previous checkpoint `2d85a6c`.

* The 2d85a6c Windows package and both desktop jobs passed, including the hosted Linux Playground. The service job timed out waiting for a browser label when the second flow was armed. The browser was inferring the trigger state from the next worker poll, a timestamp that can be in the past between checks.
* The run API now reports the actual armed state from the initial event, run status and progress. Both participants see that a flow is waiting for a new task. Tested immediately after launch, with a stale scheduler deadline, after triggering and after expiry. In backend, `composer test -- --filter FlowTest` passed 5 tests / 384 assertions. PHPStan and the web build passed, Vitest 7 passed. The full flow browser case passed in 29.4 s through a private local nginx, FPM and gateway on the test DB.
* Next checkpoint the conventional deployment and packaged service, rerun the entire browser suite and monitor the fixed workflow. OpenAPI, developer data, remaining documentation and final security checks are pending.

## 24 · Conventional Debian deployment

Previous checkpoint `a006740`.

* Added nginx, a private FPM pool, systemd templates for HTTP, one gateway, separate migrations and retention, a service bundle script and the deployment guide. systemd supplies secrets as mounted credentials and a private writable runtime directory. No unit was installed or enabled. DNS, live TLS, hardening under systemd and backups require a designated host.
* `composer analyse -- --no-progress` passed. `composer test` before the added trigger assertions passed 39 tests / 1732 assertions. `node --test tests/realtime.mjs` passed all 3 against the isolated HTTP pool on 8796 and the gateway on 8797 with a dedicated runtime directory.
* `./scripts/verify-debian` uses Debian 13 nginx 1.26.3, PHP-FPM 8.4.27 and user-mode systemd unit syntax verification. The first browser run found an empty FastCGI Authorization parameter shadowing cookies. Corrected the template with if_not_empty, removed six synthetic accounts, added successful registration, cookie, invalid bearer, enrollment, ticket and deletion checks and reran successfully. The flow browser case passed with a pool saturation warning during concurrent refresh. Profile capacity before public use.
* Next build and inspect the service archive from this commit, exercise all browser cases through nginx, provide optional synthetic data and OpenAPI, cover stale consent across tabs and repeat the full test matrix.

## 25 · Packaged service smoke test and development fixtures

Previous checkpoint `ef1216e`.

* Built `python3 scripts/package-service.py` from ef1216e. It inspected 1,728 archive entries. SHA-256, fresh extraction, revision match, production autoload and catalog, migration and dry-run retention checks passed. Ran the unpacked gateway and nginx/PHP-FPM through `./scripts/verify-debian -- bash -ec 'cd web && IP_TEST_PWA=1 npm run test:e2e'` with the test driver in the original checkout. All six browser cases passed. Six PHP workers reached peak concurrency during refresh. No synthetic accounts remained. Restored the local development gateway and Vite.
* Added `scripts/demo.py` for two removable development accounts with generated credentials, friendship, group, flows and rewards. No automatic sharing. Python compilation and ignore checks passed. Runtime setup/removal to be verified when the healthy service's registration quota renews. Switched hosted browser checks to the preinstalled Chrome executable after long download steps, and added a full Compose demo check. `actionlint` and `git diff --check` passed.
* Next verify CI from this checkpoint, finish OpenAPI and contract verification, investigate redundant browser loads, stale consent and other security issues, then complete operator and developer references and final artifact verification.

## 26 · Sound choice visibility and CI verification

Previous checkpoint `340c48a`.

* Hosted run 51584685973 passed the complete Compose job including the live .NET and browser-to-tray scenario, demo setup/removal and health checks. The Windows build/tests, web and service jobs passed. The Linux Playground job confirmed Chime was still selected after attempting to choose Bell through the dropdown. The title now made a selection error distinguishable from a misread label.
* Made all three approved choices visible as a native radio group. The test locates the active radio, verifies selection, checks the exact preview name and confirms completed playback without a name change. `dotnet build Interaction.slnx --no-restore` succeeded for both targets with no warnings and `./scripts/verify-tray --playground` passed the 13 modules, all three sounds, cancellation, local stop and Exit. Await hosted confirmation and rebuild the final Windows ZIP after desktop changes.
* Next finish tests against the OpenAPI contract and write the API reference. Continue checking stale consent, browser request volume, lifecycle reliability, setup and remaining documentation.

## 27 · Complete HTTP contract and example verification

Previous checkpoint `1f07311`.

* On resumption read the engineering instructions and checkpoint log, checked origin at 1f07311 and recovered the pending contract changes. GitHub run 51585628833 passed all five jobs including Compose and the revised sound choices. Windows package and installation workflow 51585628901 passed. The setup artifact is limited to the workflow retention period. Local network restrictions previously prevented copying that archive here.
* Added the standalone OpenAPI 3.1 file, a catalog and flow-aware generator, route, role and response coverage tests, schema checks on service test exchanges and the HTTP guide. A dedicated real-service journey covers all 56 operations. Regeneration is checked in CI. The validator is development-only.
* `node scripts/flow-schema.mjs`, `node scripts/openapi.mjs`, `python3 -m openapi_spec_validator contracts/openapi.v1.json` (0.9.0), `actionlint` and `git diff --check` passed. `composer validate --no-check-publish` reports only the intentional missing license. PHPStan clean. `composer test` passed 42 tests / 4263 assertions, including 3 contract tests / 664 assertions. `python3 scripts/demo.py --create` generated a private mode-0600 file, correctly refused a second creation and `--remove` deleted both accounts and file.
* Next investigate synchronizing profile changes with consent, avoiding duplicate fetches and failure handling. Then finish README, tests and Windows checklists, roadmap, security review, regression and final packages.

## 28 · Protect consent across tabs

Previous checkpoint `555ed31`.

* On resumption read the engineering instructions and history. Hosted run 51630849656 passed all five jobs for 555ed31. Found stale profile saves, friend permission replacements and individual link activation could undo a later change. Extended the safety revision, separated display-only edits from explicit reward choices and added bilingual conflict handling. A name-only device edit now preserves active work. Updated the API, protocol and decision log.
* The first schema check caught a positional status argument and PHPUnit discovered a helper name collision. Fixed both. Regenerated the v1 contracts, validated OpenAPI and ran PHPStan successfully. `composer test` passed 44 tests / 4652 assertions including stale and missing revisions, completed withdrawal, local re-enablement, emergency stop and rename during execution. Restarted the development worker. In web, `npm run typecheck`, `npm run build` and `npm run test:e2e -- e2e/rewards.spec.ts e2e/friends.spec.ts e2e/guest.spec.ts` passed four browser cases, including conflicting edits on an open form. No synthetic accounts remained.
* Next bound redundant browser reads and improve recovery after failed refreshes. Continue desktop reliability and security checks, then finish the development, testing, roadmap and release references, rebuild artifacts and run final regression. Interactive Windows acceptance is outstanding.

## 29 · Bounded browser refresh and reconnect recovery

Previous checkpoint `632d51d`.

* Hosted run 51632082221 passed all five jobs. The service now returns the initial private activity revision before loading the current session. Avoid redundant initial panel loads, bound background panel reads to two per tab, drop superseded results, apply newer safety flags immediately and retry a failed refresh on the next heartbeat. Writes and emergency controls remain independent of the read queue.
* A local Chromium Safety Center probe with 240 ms added response delay saw 9 initial GETs become 4 and 12 visibility notifications require 3 profile reads instead of 12. Peak outstanding reads during that burst fell from 10 to 2. This was an isolated browser exercise, not capacity testing.
* OpenAPI regeneration and validation and PHPStan passed. `composer test -- --filter "RealtimeChangeTest|HttpContractTest"` passed 7 tests / 853 assertions. Web typecheck and build passed, Vitest 11 passed. The sign-in test recovered from a deliberately lost read without any further change. With test MySQL, Redis and an isolated gateway, `./scripts/verify-debian -- bash -ec 'cd web && IP_TEST_PWA=1 npm run test:e2e'` passed all six production-browser cases. No FPM saturation warning in this run.
* Restored Vite on port 5173. Next review native origin, credential and frame validation, tray availability and concurrent invitations, then complete operator docs, regression checks and artifact builds. Windows interactive checks remain pending.

## 30 · Native transport validation and Windows shell fallback

Previous checkpoint `6300ecc`.

* Hosted run 51632968768 passed all jobs for 6300ecc. Restricted development HTTP to explicit loopback names, rejected non-origin inputs before URI normalization, checked the exact enrollment scope, ticket shape and resource IDs, and disabled WebSocket handshake redirects. Rejected malformed grants and duplicate policy IDs. Windows now checks that the shell taskbar exists before hiding. A missing tray host keeps the UI accessible.
* `dotnet build Interaction.slnx --no-restore` succeeded for both targets with no warnings. `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test Interaction.Tests --no-restore` passed 36 tests (0 skipped) including real delivery, scope mismatch, corrupted credentials, invalid origins, rejected HTTP and WebSocket redirects to a separate local listener and malformed ticket refusal.
* Updated the Windows installer smoke test to distinguish actual shell presence from the safe no-shell path. Hosted execution pending. Next exercise tray Stop, multiple invitations, connection failure, automatic reconnection and single-instance restore in repeatable Linux checks. Complete remaining release documentation, builds and final regression.

## 31 · Concurrent invitations and extended tray acceptance

Previous checkpoint `b0d4ccd`.

* Hosted runs 51633496904 and 51633497066 passed for b0d4ccd. Windows reported a taskbar, successful install, X and minimize hiding, same-process restoration after both actions, UI Automation Exit and uninstall. This does not verify icon appearance, double-click, receipt or notifications on Windows 10 and 11.
* Added individual status, Show and Dismiss controls for active windows in desktop Safety Center. Invitations wait half a second before enabling Accept. Stop and decline stay immediate. New windows choose positions that minimize overlap. The first native check found three windows sharing the center on a display without a primary flag. Used the current window's screen and applied placement after mapping. Corrected a name collision during compilation.
* After both targets built cleanly and the web typecheck passed, ran `./scripts/verify-tray` twice, passing in 23.1 and 23.3 seconds. The real browser and native receiver now check minimize, second launch, X, receipt in tray, approval, OCR, revocation and rejection, connection loss via an opaque local relay, reconnect without replay, three distinct invitation positions, tray Stop during execution, five cancellations, end of guest access, restore by double click and explicit Exit. Disposable X11 services can print shutdown warnings after the test has confirmed receiver process termination.
* Next make outstanding local versus account-wide safety changes unambiguous during outages, finish documentation, review remaining security and usability risks and run final regression and release builds.

## 32 · Explicit local safety and account confirmation

Previous checkpoint `089c6c1`.

* Hosted runs 51634336449 and 51634336207 passed for 089c6c1. The desktop now keeps a local-only notice while waiting for server safety confirmation and warns when preferences cannot be saved. Reject missing safety flags and old revisions as confirmation. Keep reconnect labels stable. Expose errors for hidden-window operations.
* `dotnet build Interaction.slnx --no-restore` succeeded for both targets. `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test Interaction.Tests --no-build` passed 40 tests with no skips. `dotnet package list --vulnerable --include-transitive --no-restore` reported none. VSTest issued an artifact-directory fallback notice. The web typecheck and build passed.
* Added another outage after tray Stop. The first runs exposed a full-screen OCR buffer limit and keyboard navigation landing on Settings during reconnect. Limited the check to the notice region and located the actual visible tray Stop label with OCR before clicking. `./scripts/verify-tray` passed in 27.7 s including the second offline Stop, local-only warning, account state before and after reconnection, warning clearance and Exit. The Windows notification area and audio still need a Windows 10 and 11 acceptance run.
* Next finish setup, testing and roadmap documentation. Verify the setup steps, service security and release packaging, rerun regression, monitor hosted checks and deliver local artifacts without publishing.

## 33 · Isolate the native tray menu in acceptance tests

Previous checkpoint `eaec0a9`.

* Windows installer run 51635280068 succeeded for eaec0a9. In platform run 51635280091 the hosted tray test timed out waiting for Stop to clear local activity. The OCR region could also contain an invitation's Emergency stop control. Locate only the visible Xfce popup, find its label, click relative to that window and require it to close.
* The isolated local `./scripts/verify-tray` passed in 29.8 s with both online and offline stops. `cd web && npm run typecheck` passed. On resumption verified the branch against `git ls-remote --heads origin`, the pending menu change, the tray log, local port health and typecheck. Hosted validation pending.
* README and TESTING are in progress. Next check hosted results, finish guidance and review consent, results, safety and release artifacts.

## 34 · Reproducible setup and acceptance documentation

Previous checkpoint `8a13a17`.

* All five hosted jobs passed for 8a13a17 (51678667376), including the full Compose stack, live .NET receiver and extended native scenario. Added README, test procedures, Windows 10 and 11 acceptance matrix, roadmap, product guide, trust boundaries, request sequence and extension guidance. Use `docs/TESTING.md` for dependencies and concrete commands.
* Added LF normalization for cross-platform checkouts and exclusive creation of the PowerShell environment file. On a disposable copy ran `./scripts/init-env` twice, confirmed two random credential fields, mode 0600 and unchanged file digest. `docker compose config --quiet`, `actionlint`, `./scripts/check-assets`, `cd web && npm run icons` (no drift), `./scripts/check-docs` (14 documents and 107 links) and `git diff --check` passed. Windows PowerShell verification is in CI and has not run yet.
* The catalog declares a selected-kind result on Surprise but only the concrete request kind is currently returned. Next align the server result and OpenAPI, clarify consent before approval and review remaining safety issues. Rerun regression and prepare packages. No production deployment or signing.

## 35 · Verify Surprise selection and explain shared results before acceptance

Previous checkpoint `b0ce67e`.

* Platform run 51679159452 passed all five jobs for b0ce67e including native Windows PowerShell setup and reusing credentials. Added the catalog's promised `result.selected` to completed Surprise summaries. Derive it only from the authorized concrete request, including for earlier records. Show that origin and click counts in web history. Regenerated the contract, updated both protocol guides and tested an out-of-scope pool and forged result.
* Desktop Surprise now independently requires a bundled localized example, five-second duration and at least two eligible choices in common. Invitations explain answer sharing, local typing, click counts, possible task triggers, audio and point values before acceptance. Classify Unicode scalars to reject invisible-only supplementary-plane marks and tags while keeping legitimate emoji sequences.
* OpenAPI validator, PHPStan, `composer test` (46 tests, 4776 assertions before three additional Unicode cases), `composer test -- --filter CatalogTest` (3/102), web production build and Vitest (11) passed. Both desktop targets built without warnings. Restarted the gateway. Live `dotnet test Interaction.Tests --no-build` passed 41, skipped 0. `./scripts/verify-tray` passed in 26.2 s. `./scripts/check-docs` passed.
* Next broaden the live protocol test across the full interaction catalog. Review session handling, native shutdown and Windows coverage, then build and recheck all deliverables.

## 36 · Exercise every catalog module through the real .NET transport

Previous checkpoint `421f9ae`.

* Both hosted runs for 421f9ae passed (51679642614 and 51679642618). Added another live C# transport case. A separate synthetic owner opts into rewards, grants all 13 kinds, sends each Polish example through a guest session and compares the independently accepted desktop delivery to the shared catalog. Programmatic decisions verify the return path and the awarded ledger amount. Actual UI checks remain separate.
* Upgraded the test SDK to the current stable 18.13.0 and regenerated the test lockfile. `dotnet restore Interaction.slnx --locked-mode`, `dotnet build Interaction.slnx --no-restore` succeeded for both targets. Live tests passed before and after the SDK update (42, no skips). The .NET CLI still reports a fallback to a user-private directory for test runner artifacts. No temporary service accounts remained.
* Account security enhancements including password changes and a bound on active browser sessions are in progress. Complete their UI, tests and docs before the next checkpoint.

## 37 · Password changes, bounded browser sessions and concurrent login safety

Previous checkpoint `2e3bd4a`.

* Both hosted runs for 2e3bd4a passed (51680149444 and 51680149413). NuGet reported no vulnerable packages in the dependency tree. Added Settings password change and authenticated `PATCH /me/password`. End all browser sessions on success, recheck verified password hashes under account locks and preserve separately managed desktop and Open Link access. Count confirmation attempts across change and deletion. Cap active browser sessions at 24 with audited retirement of the oldest. Added bilingual UI guidance, account events, contract and protocol checks.
* OpenAPI generation and validation passed (57 operations, 81 schemas), PHPStan clean. `composer test` passed 49 tests and 5030 assertions. On a separate four-worker test API, MySQL, Redis and the real gateway, `node --test tests/realtime.mjs` passed all 3 including password rotation against two simultaneous logins, invalidation of the earlier browser ticket and socket and preservation of the live device. `npm run build` and Vitest passed (11). The mobile Playwright sign-in case passed in 19.2 s, including incorrect current password, differing new entries, two browsers signed out, successful new sign-in, axe, English and Polish. The local demo database is empty.
* Next broaden Windows package UI Automation and desktop identity isolation. Check startup opt-in and opt-out, start minimized, close-to-exit and offline emergency behavior on the hosted runner. Preserve remaining physical-machine checks.

## 38 · Isolate local activity and exercise Windows safety preferences

Previous checkpoint `ba2f67f`.

* Platform run 51680697382 passed all five jobs for ba2f67f. Clear recent local receipts when enrolling, disconnecting or losing authorization. Ignore delayed confirmations from an old receiver, localize outcomes at render time and identify Playground versus incoming results. Windows users can manage remembered sign-in after connecting. Added device-limit guidance and made the failure to protect a credential visible across onboarding.
* Added explicit checkbox accessibility names. Extended the disposable Windows installer smoke test to invoke offline Stop and resume, configure and remove startup, start minimized, open the existing process and verify configured close-to-exit. Added a Windows test project for opt-in DPAPI protection, origin binding, malformed or expired data and clearing storage without real user credentials.
* `dotnet restore --locked-mode` and both build targets passed. The new Windows-only project compiled and explicitly skipped all 3 cases on Linux. Web typecheck, actionlint and docs link checks passed. `./scripts/verify-tray --playground` passed all 13 plus all clip choices, cancellation, offline Stop and Exit. `./scripts/verify-tray` passed in 25.8 s. The previous Windows smoke run passed before these additions. Check hosted results for this revision before crediting these cases.
* Next assess the layout at effective screen sizes typical of scaled laptops, exercise desktop enrollment boundaries, review the guest panel and complete regression, operator checks and release artifacts.

## 39 · Check startup opt-out with an absent registry value

Previous checkpoint `135a350`.

* All five checks passed on 135a350 (51681185245), including 3 Windows DPAPI tests. The expanded Windows packaging job 51681185278 got past install, close, restore and minimize, then failed while checking for a missing app startup value in an existing Run key. Windows PowerShell threw despite SilentlyContinue. Read the value with the .NET registry API and an explicit null default. The opt-out assertion remains in place.
* Rerun the expanded smoke job on Windows to confirm the correction. In parallel, reproduce small work areas with a private Xvfb desktop at 800×500. The original 1080×732 window placed emergency controls and Exit outside the work area. Fit it and check both languages, Settings and Playground before shipping.

## 40 · Keep desktop safety controls in view at compact sizes

Previous checkpoint `e603f30`.

* All five hosted checks passed on e603f30 (51681949097). Windows package run 51681949061 also passed with a taskbar present. It reported X and minimize hiding, restoring on each second launch, offline Stop and resume, startup registration and removal, start minimized, close-to-exit, explicit Exit and uninstall. Sign-in after an actual logout, interacting with the icon and the rest of the physical Windows matrix still need verification.
* Fit the window to the scaled work area, check bounds on display changes, reserve fixed space for Pause, Stop and Exit and let the content scroll. Collapse navigation and switch the Playground list to a selector on small screens. Preserve live input and focus as columns reflow. Display the hour for a 60-minute focus timer.
* Viewed English and Polish layouts on private X11 displays at 800×500, 640×420 and 540×345. After changes, `dotnet build Interaction.slnx --no-restore` succeeded for both targets, `./scripts/verify-tray --playground` passed including the new 616×364 resize, visible safety controls and edited message retention, then `./scripts/verify-tray` passed (26.1 s). `./scripts/check-docs` and `git diff --check` passed. These checks do not cover real mixed-DPI hardware.
* Next reproduce delayed guest panel responses during cancellation and correct any stale presentation. Recheck desktop enrollment boundaries, release packaging and operator guidance.

## 41 · Keep cancelled guest requests cancelled on slow connections

Previous checkpoint `a9bb1bb`.

* Hosted platform run 51752602162 passed all five checks for a9bb1bb. Windows package run 51752602178 passed and produced the unsigned installer and portable archive.
* Reproduced a presentation bug by holding a real guest HTTP response until a newer cancellation reached the browser. The original guest panel reverted briefly to Awaiting approval. The service had already cancelled the request. Ignore superseded reads and stale errors, derive availability from the socket, and tie pending feedback to the request ID. Keep a document-local guest token for replacement when storage is disabled. Localize access feedback when language changes.
* The new regression initially failed as expected, then `npm run test:e2e -- e2e/guest.spec.ts -g 'PIN and mobile'` passed in 25.9 s. The test also confirms release of the previous anonymous slot when switching links with storage blocked. `npm run build` and all 11 Vitest tests passed. Debian unit and service checks plus all 6 production browser cases passed using `./scripts/verify-debian -- bash -ec 'cd web && IP_TEST_PWA=1 npm run test:e2e'`. FPM reported its six children were all busy during this run. Inspect bounded concurrency and document sizing before any pilot. Documentation link and diff checks passed.
* Next bind desktop policy to enrollment expiry and verify mutation receipts. Review local withdrawal during concurrent edits. Retest the real tray path, then prepare final packages and a handoff report.

## 42 · Verify enrollment boundaries and apply desktop withdrawals first

Previous checkpoint `44b7af2`.

* All five hosted checks passed on 44b7af2 (51753360102), including the held-response cancellation check. The desktop now verifies the returned device label and checks the ID in permission and removal receipts. Snapshots cannot extend the original enrollment, request or start deadlines. A task invitation cannot silently change its flow authorization.
* Move the permission-save lifecycle into the receiver. Withdraw locally first, persist the local reduction, show progress and reject overlapping saves. A failure, Stop or changed generation prevents late approval of new types. The confirmation no longer blocks Disconnect. Added receipt, lifetime and four delayed-save outcomes to automated tests.
* `dotnet build Interaction.slnx --no-restore` succeeded for both targets. `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test Interaction.Tests --no-restore` passed 49, no skips. `./scripts/verify-tray` passed again in 51.0 s against the real service. Documentation links and diff checks passed. The .NET SDK still reports a user-private test-artifact directory.
* Next measure a local HTTP burst alongside a real device socket and Stop, inspect FPM sizing and verify the protocol suite using shared local test helpers. Follow the packaging and hosted runs to completion.

## 43 · Measure local traffic and service-side emergency cancellation

Previous checkpoint `0ea099f`.

* Hosted runs 51754188982 and 51754188949 passed on 0ea099f. Windows unsigned artifact 17836006615 is retained for seven days. Extracted the loopback test client, blocked redirects and added a bounded test-only concurrency check. The original `node --test tests/realtime.mjs` passed all three cases on the four-worker API with MySQL, Redis and the real gateway.
* Ran `./scripts/verify-debian -- node --test tests/pilot.mjs` twice on this two-CPU, 8 GiB host, using six on-demand FPM workers. Both runs passed 380 measured authenticated reads and three active guest stops. Each stopped visit was denied and its cancelled work did not restart on resume. The sample is synthetic, on loopback with HTTP, a test database, a small account history and a protocol receiver. It excludes desktop rendering, TLS and WAN latency.
* Without OPcache, p95 reads at 1/3/6/9 concurrency were 101.6/126.5/350.2/382.0 ms. Stop arrived at the socket after 184.1/386.9/540.2 ms with 1/6/9 overlapping reads. With the recommended Debian OPcache module active, p95 was 26.0/35.8/66.5/100.2 ms. Stop arrived after 152.2/197.2/152.0 ms. Both runs reached the pool limit during a burst. Keep the six-worker starting point and size for real hardware and memory before any pilot. Added an FPM OPcache preflight, interpretation guidance and reproducible commands. No accounts remained. Docs and diff checks passed.
* Next assess the user-facing flow preview and consent explanation, Windows visibility evidence, and final review and recovery materials.

## 44 · Try flow branches before asking anyone to participate

Previous checkpoint `fab0ecd`.

* Hosted run 51754618326 passed all five checks for fab0ecd. Added a bilingual flow preview using one server validation of the draft. Authors can try answers, decline an invitation or reset the projection. Every branch still needs permission. The preview sums delays and possible points locally and never starts a run.
* `cd web && npm run build && npm test` passed, 15 tests including four preview cases. `npm run test:e2e -- e2e/flows.spec.ts` passed with two real accounts and a protocol receiver in 68.5 s. The test confirmed one validation request, no writes, no device invitations, keyboard focus restoration and an unchanged draft. Reviewed desktop and 360-pixel phone layouts and ran axe checks including Polish dark mode. `./scripts/check-docs` and `git diff --check` passed.
* Next run all six browser cases against Debian FPM and nginx, extend packaged Windows verification, and capture a review walkthrough against synthetic data. Physical Windows desktops, independent review and distribution decisions remain open.

## 45 · Exercise cancellation in the installed Windows application

Previous checkpoint `c80773d`.

* Hosted run 51755873163 passed all five checks for c80773d. The OPcache-enabled `./scripts/verify-debian -- bash -ec 'cd web && IP_TEST_PWA=1 npm run test:e2e'` passed unit syntax, FPM and nginx routing, authentication and all six browser cases including the preview. Vite was restored on loopback.
* Extend the hosted Windows package smoke test. Check accessible Pause, Stop and Exit bounds after a resize. Invoke Dismiss and Stop in distinct offline Message windows and verify the persisted pause state. Look for the exact public offline icon label on the taskbar or overflow and require its removal if Explorer exposes it. No unrelated shell contents are recorded.
* `./scripts/check-docs` and `git diff --check` passed. Windows test changes require an actual hosted run. Next inspect that result, finish the synthetic walkthrough and review remaining safety and distribution checks.

## 46 · Read and restore Windows bounds in the same coordinate system

Previous checkpoint `e25ce74`.

* Hosted Windows package run 51756431715 installed and launched the app. It passed close and minimize, restoration, the compact control check, Stop and resume. It failed the test harness size restoration check before the Playground portion. UI Automation's accessible rectangle and the outer dimensions expected by SetWindowPos need not match.
* Capture and compare the width and height with GetWindowRect on both sides of the resize. Still check visibility, enabled state and containment with UI Automation. `git diff --check` passed. Rerun the Windows workflow and inspect every result before relying on the expanded test.

## 47 · Localize counts throughout the browser interface

Previous checkpoint `1154420`.

* The five platform jobs for e25ce74 passed (51756431752). While capturing the real browser and native receiver with a synthetic owner, found singular session and desktop totals displayed as English plurals. Use Intl.PluralRules for the English and Polish inflections of requests, sessions, devices, active links, nodes, steps and points.
* `cd web && npm run build && npm test` passed 17 tests. `npm run test:e2e -- e2e/guest.spec.ts e2e/rewards.spec.ts` passed all three cases, including exact session and device counts and total earnings after redemptions. No guest token or owner URL appears in the walkthrough images. Both synthetic accounts were deleted.
* Next inspect the corrected Windows verifier on a fresh runner, improve readability of the flow canvas on laptops and small screens, and refresh the walkthrough against the running service.

## 48 · Identify the packaged preview without depending on implicit null conversion

Previous checkpoint `9be72c7`.

* Hosted run 51757045359 passed the five platform jobs for 9be72c7. Windows package run 51757045408 passed the corrected size restoration check and failed to locate the Message window by native title. Earlier checks of the same packaged build passed compact Stop and resume, close and minimize and two launch handoffs.
* Pass a native null wildcard in the C# interop wrapper instead of relying on PowerShell string conversion. Fall back to the same exact accessible title among windows owned by the launched process. Require visible, enabled Dismiss and Stop, a real window closure and the expected persisted pause state. Added diagnostic steps that disclose no user data. `git diff --check` passed. Windows rerun required.

## 49 · Fit the visual editor to the available space

Previous checkpoint `f65c055`.

* The old example layout reduced step titles to roughly eight pixels on a laptop. Choose the most legible reading direction on an available canvas, support manual direction changes and provide Zoom to selection. Moving a step updates coordinates, changing the view preserves the draft and history. Selecting from the inspector centers the step.
* `cd web && npm run build && npm test` passed 19 tests. The six-step quiz showed 171-pixel cards in a 1440-pixel browser and 231-pixel cards with Zoom to selection. Checked 328-pixel and Polish desktop layouts including axe scans. `./scripts/verify-debian -- bash -ec 'cd web && IP_TEST_PWA=1 npm run test:e2e'` passed the Debian checks, flow execution (42.2 s), friends, both guest cases and PWA before an interruption. The last rewards result could not be collected. Repeat the entire suite before handoff.
* Verified `git diff --check` and `./scripts/check-docs`. Captured a new walkthrough using a real receiver connected to the local service. Next preserve the desktop accessibility improvements, verify the packaged Windows app and complete the walkthrough.

## 50 · Label desktop challenges for assistive technology

Previous checkpoint `c6f4989`.

* The verification logs survived workspace recovery. The .NET solution built with zero warnings and zero errors using `dotnet build Interaction.slnx --no-restore`. The real offline `./scripts/verify-tray --playground` test passed a compact resize, all 13 renderers, three sound choices, audio cancellation, emergency Stop and Exit. `./scripts/check-assets` and documentation links passed. The local MySQL and Redis test and development databases had no remaining test accounts.
* Give the typing input a stable accessible name, update the click target's accessible name after each click, and show singular point consent text for a one-point offer. Physical screen reader checks remain open.
* Next verify all live receiver tests and the tray scenario again. Monitor the hosted Windows package run to completion. Finish the walkthrough and review the service and source artifacts.

## 51 · Walk through a live guest request and both quiz outcomes

Previous checkpoint `210f005`.

* Hosted Windows package run 51791137799 passed on 210f005. Verified per-user setup, launch, hide on close and minimize, both restorations, compact safety controls and size restoration, active Message dismissal and Stop, startup opt-in and opt-out, start minimized, close-to-exit, explicit Exit and uninstall. Explorer did not expose the offline tray item to UI Automation. Keep visibility, actual tray gestures, notifications, sign-in startup and remote delivery on Windows 10/11 in the manual matrix. Review artifact 17851265541 is unsigned and retained by Actions for seven days.
* `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test Interaction.Tests --no-restore` passed all 49 tests with the same test SDK notice about the user-private temporary directory. `./scripts/verify-tray` passed the live native scenario again in 49.8 seconds. Verified the remote branch at 210f005. `actionlint`, `docker compose config --quiet`, `./scripts/check-assets`, `./scripts/check-docs` and `git diff --check` passed.
* Added the walkthrough and nine live screenshots taken with disposable test data. Checked PNG metadata, confirmed the guest credential was absent and removed the synthetic account. Next finish verifying the full PWA suite and harden object parsing against duplicate field names before preparing artifacts.

## 52 · Reject ambiguous object names at the service and import boundaries

Previous checkpoint `1806262`.

* Hosted run 51791137733 passed all five checks for 210f005. A fresh OPcache-enabled `./scripts/verify-debian -- bash -ec 'cd web && IP_TEST_PWA=1 npm run test:e2e'` passed all six browser cases on that build, including the final rewards check.
* Reproduced a documented uniqueness violation. A synthetic authenticated safety request with two spellings of the same action property returned 200 and applied the last value. The original implementation failed two new regression cases. Native JSON parsing now has a linear check that decoded object members account for all source members, including escaped aliases. HTTP returns 400 with unchanged state. Socket input fails before dispatch. The flow importer rejects repeated properties and malformed UTF-8 before transmitting a definition. These tests found no way to acquire another user's permissions.
* `composer analyse -- --no-progress` passed. `composer test` passed 52 tests and 5,076 assertions with the expected simulated wakeup fault. `node --test tests/realtime.mjs` passed all three groups after a worker restart. `npm run build && npm test` passed 22 web tests. The live two-user `npm run test:e2e -- e2e/flows.spec.ts` passed in 48.0 s including ambiguous import rejection. Regenerated the OpenAPI definition and verified all 57 operations and 81 schemas with `python3 -m openapi_spec_validator contracts/openapi.v1.json`. Link and diff checks passed.
* Next try the supported notification area overflow control on the hosted Windows desktop, check package provenance and complete the final clean install checks.

## 53 · Check the Windows notification overflow when available

Previous checkpoint `1f2165f`.

* The package smoke test on an empty hosted Windows profile now checks the exact public status in the icon name or help text. When the taskbar does not expose it directly, the test can invoke the standard Show hidden icons control via UI Automation. It reports when the shell prevents inspection. It never logs unrelated taskbar contents or sends global input.
* `actionlint`, `./scripts/check-docs` (15 documents, 125 links) and `git diff --check` passed. Windows-specific results pending the hosted job. Physical Win10/11 verification remains necessary even if the hosted probe succeeds.
* Next inspect the hosted jobs and artifact checksums, test clean packaging including production-only installations, and verify recovery and handoff instructions.

## 54 · Exercise extracted service bundles with separate operator credentials

Previous checkpoint `1c71a92`.

* At 1c71a92, Actions runs 51792086276 and 51792086264 passed every platform and package job respectively. The hosted shell still omitted the icon from UI Automation. Installer tests for launch, close, minimize, restore, offline Dismiss and Stop, startup preferences, explicit Exit and removal passed. The unsigned installer is in seven-day artifact 17850847303.
* `python3 scripts/package-windows.py`, `unzip -tq`, `python3 scripts/package-service.py` and SHA-256 checks passed. The service bundle contained 1,729 entries, the expected revision and 18 production dependencies. Added `scripts/verify-debian --release <directory>` and the [repeatable procedure](TESTING.md#check-a-packaged-service-on-debian). Reject a missing or invalid revision, a development vendor tree, remote MySQL or Redis and invalid options. Checked six negative startup cases. The temporary credentials are excluded from the template checks and external commands.
* Tested the extracted 1c71a92 bundle on loopback with fresh Oracle MySQL 8.4.13 and an isolated Redis 7 using only the documented commands and key prefix. Confirmed the grants, Redis denial without authentication and systemd-style credential files. The migration login applied six migrations then skipped them on the second pass. The application login had only SELECT, INSERT, UPDATE and DELETE. `php backend/bin/prune.php --dry-run` passed. No system services were installed.
* Ran three isolated release checks through nginx and PHP-FPM with OPcache. `IP_TEST_PWA=1 npm run test:e2e` passed all six cases. `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test desktop/Interaction.Tests --no-restore` passed all 49 with the temporary-directory SDK notice, followed by `./scripts/verify-tray` passing the real native 11-step scenario in 42.9 s. `node --test tests/realtime.mjs` passed all three groups with HTTP through FPM and WebSocket on the extracted gateway. Confirmed no synthetic users, gateway errors or ACL errors remained. Disposed the private data services after each suite. Documentation and diff checks passed.
* Next try the supported Windows shell rectangle query for the test receiver. Physical Windows, TLS, boot, backup and independent review remain open.

## 55 · Verify the receiver icon lifetime independently of the Explorer overflow view

Previous checkpoint `b1c8ca4`.

* The hosted smoke test now uses the documented `Shell_NotifyIconGetRect` query scoped to the installed app's UI thread and first WinForms icon. If the shell reports its rectangle, close and minimize must retain it and explicit Exit must remove it. There is no dependency on this diagnostic in the actual desktop app. A missing initial rectangle is reported separately from the UI Automation result. Neither probe substitutes for human operation on Windows 10 and 11.
* Locally compiled the embedded C# with Roslyn in C# 5 mode and warnings as errors. `actionlint`, `./scripts/check-docs` and `git diff --check` passed. Restored development Vite and verified the loopback health response. Next inspect the hosted suite, check the packaging evidence and review any remaining gaps before handoff.

## 56 · Preserve a local stop across interrupted preference writes

Previous checkpoint `f111e9a`.

* The five platform jobs passed for f111e9a. Windows run 51793496764 reported an icon rectangle after both close and minimize and passed preview Stop. Its next preference poll timed out waiting for resume. That version of the check could not distinguish a UI failure from a disk failure. The harness now verifies the two results separately and opens the file with delete sharing so polling cannot prevent an atomic replacement.
* Reproduced a separate problem with real temporary preference files. An incomplete replacement left the old automatic settings eligible on restart. Eight new negative cases initially failed. Startup now treats an uncommitted file, inconsistent pending safety flags or malformed permissions as unreadable. It opens visibly paused with links off, no automatic connection and account review guidance. Local actions take effect before saving. A failed save remains visible and the app retries the latest settings on three checks and at Exit. Added a hosted UI case that deliberately holds the file while stopping, then checks the saved state after releasing it.
* `dotnet build Interaction.slnx --no-restore` succeeded without warnings or errors. `dotnet test Interaction.Windows.Tests --no-restore` passed 11 portable profile checks on Linux and explicitly skipped three DPAPI checks and the Windows file-sharing test. Same test SDK temporary-directory notice. `actionlint`, asset, documentation and diff checks passed.
* Next verify Windows file sharing, persisted safety, shell removal and all CI jobs. Recheck the offline and live Linux UI. Review access to emergency controls from modal web forms.

## 57 · Keep emergency withdrawal available while a form or menu is open

Previous checkpoint `3f8c543`.

* Hosted runs 51794216263 and 51794216323 passed all platform and Windows package jobs for 3f8c543. The Windows worker passed 15 profile, DPAPI and file-sharing checks. It confirmed the installed app's own shell icon rectangle after close and minimize and its removal at Exit. It exercised an actual blocked save, immediate local Stop and successful persistence after release. UI Automation could not verify visual exposure in Explorer. Actual Windows 10 and 11 still need the [manual checks](TESTING.md#windows-10-and-11-acceptance). Unsigned installer and portable ZIP are in seven-day artifact 17852202304.
* Linux `./scripts/verify-tray --playground` passed all 13 modules, three sounds and offline controls. `./scripts/verify-tray` passed in 52.5 s. Rebuilt and verified the Windows portable archive with `python3 scripts/package-windows.py`, `unzip -tq` and SHA-256. NuGet reported no known vulnerabilities in four projects including transitive dependencies.
* Confirmed the open mobile menu and password form both left zero reachable Stop buttons. Added a dedicated control in every signed-in dialog and the menu. Preserve deliberate focus on open. A failed Stop stays visible after closing the dialog. Replaced the editor's blocking browser confirmation with a cancellable accessible decision that still allows live updates and Stop.
* The slow-response test found an ended guest still had an active control after a delayed history response. The service had already cancelled the interaction, paused, disabled links and denied access with HTTP 410. Moved guest history to the shared revision-aware reader. The regression check now watches for even a transient stale control. A first expanded suite timed out during simultaneous packaging and left one disposable registration. Verified and removed only that synthetic record, extended the overall scenario timeouts and kept the individual assertions unchanged. The slow-history case failed on the old loader and passed in 37.0 s on the new loader. Both development and test databases had zero users on recovery.
* `npm run build && npm test` passed all 22 unit tests. `npm audit` reported zero vulnerabilities. The interrupted nginx/FPM Chromium run left a passing Playwright summary. Rerun against the extracted release to capture complete output. Reviewed 320 and 360 pixel dialogs with axe. Next add repeatable Firefox and WebKit verification.

## 58 · Run the guest, safety, flow and PWA journeys on additional browser engines

Previous checkpoint `088291b`.

* The Cloud environment returned HTTP 403 for Playwright's official browser download hosts, including the authorized retry. Used the installed Chromium for local checks. Added an isolated hosted compatibility job using the locked Playwright version, the real Compose stack and four cases each for Firefox and WebKit. It preserves the eight-registration limit and the private test reporter.
* `actionlint`, `./scripts/check-docs` and `git diff --check` passed. `playwright test --list` selected four tests for each engine. Runtime results are pending. Next inspect all six hosted jobs, validate the extracted archive and finish the review packages.

## 59 · Ship third-party notices for the bundled browser dependencies

Previous checkpoint `9d22262`.

* The extracted 9d22262 service passed all six Chromium checks through nginx and OPcache-enabled FPM with a fresh MySQL instance, two privilege sets and restricted Redis 7. Both a second migration and prune dry run were clean. Cleanup left no registered users, socket warnings or Redis ACL violations.
* Hosted run 51836060228 passed five jobs and all four Firefox cases. WebKit passed the flow editor and PWA. Two guest tests failed where they rely on network interception. Investigate these next while keeping the real service and separate offline test.
* Enabled Vite's license output for the actual web bundle. The Settings download, public offline shell, Debian smoke test and service package now include the notices. The project license remains undecided. `cd web && npm run build && npm test` passed (22 tests). Verified 20 components in the generated file including the font license. `./scripts/verify-debian -- bash -ec 'cd web && IP_TEST_PWA=1 npm run test:e2e -- e2e/offline.spec.ts'` and `./scripts/check-docs` passed.

## 60 · Isolate Playwright request interception from service workers

Previous checkpoint `62417f2`.

* The two failing WebKit cases share Playwright's request interception. Block service worker registration in those intercepted contexts, including the separate guest. Keep the PWA, flow and real tray cases on the normal worker. Replace two unbounded waits for intercepted traffic with time-limited assertions. The requests, delays, cancellations, access checks and single lost Stop are unchanged.
* `npx vue-tsc --noEmit` and `./scripts/check-docs` passed. `./scripts/verify-debian -- bash -ec 'cd web && IP_TEST_PWA=1 npm run test:e2e -- e2e/guest.spec.ts e2e/offline.spec.ts'` passed all three Chromium cases. No synthetic accounts remained. Next confirm Firefox and WebKit in CI.

## 61 · Refresh the Safety Center when visits and sessions expire

Previous checkpoint `1793105`.

* All six jobs in hosted run 51836999170 passed on 1793105, including both Chromium scenarios with dropped or delayed requests. Firefox and WebKit each passed the four guest, session, flow and offline cases. Real phone, native accessibility and physical Windows acceptance still require human review.
* Two new tests reproduced an unchanged member revision after an otherwise idle guest or second browser expired. The service was already denying expired credentials. A visible tab's fallback refresh could take 15 seconds. Include the owner's active visit and session counts in the private revision input and bound live device status by enrollment expiry. No extra fields leave the server.
* Repeated in two live Chromium contexts with a 60-second Open Link. The idle Safety Center cleared the last guest 1.61 seconds after expiry, the guest had no send control and another exchange returned HTTP 410. Verified removal of the temporary account.
* On a rollback-only sample with 5,000 expired guest links the initial count query took a median 18.54 ms per member snapshot here. After the new lookup indexes it took 1.33 ms. The extended `php backend/tests/benchmark.php` includes the old 5,000 interactions and 20,000 transitions too. It reported final p95s of 2.29 ms for a member and 3.57 ms for a desktop (30 samples per case). Local timings vary.
* Simulated MySQL committing all three new indexes before recording the checksum in the isolated test database. The old CLI failed with duplicate index 1061. The updated command recovered using the exact definition, with negative tests for mismatched column order, prefixes, tables and uniqueness. `php backend/bin/migrate.php` applied 007 on the development schema and correctly became a no-op on both databases. `composer test` passed 55 tests and 5,198 assertions. PHPStan and the documentation check passed. Next verify the complete service archive with a fresh schema and run the live protocol and tray tests.

## 62 · Expose connection status on mobile and guide keyboard navigation

Previous checkpoint `704003c`.

* All six jobs in run 51837794971 passed on 704003c. With its extracted service archive, a fresh MySQL 8.4 schema, limited runtime grants, Redis ACL and `./scripts/verify-debian --release`, the three protocol checks, 49 live .NET tests, Linux browser-to-tray scenario and six Chromium cases passed. The local pilot also checked Stop with 1, 6 and 9 concurrent reads. The first confirming device snapshot arrived within 188 ms in those samples. This is a local observation only.
* A keyboard pass found focus left on the previous sign-in link. A responsive axe check found an unnamed status link on tablets and the phone layout hid the status entirely. Use localized public section titles, focus the new content after navigation, keep the desktop state beside the safety controls and describe each cancel button with the request and its current status. Incorrect PIN feedback now returns focus to the field. Added browser assertions and a manual screen reader checklist.
* A Debian CSP probe reproduced one blocked font subset in the built PWA. Emit the small font as a separate same-origin asset. The unchanged server policy now permits all six bundled Manrope faces. The offline test loads all six from the public cache.
* `cd web && npm run build && npm test` passed (22 tests). Checked both languages at ten widths from 320 to 1,300 px, with no horizontal overflow in Safety Center and no selected axe violations at 320 or 931. Through `./scripts/verify-debian`, 135 forward and reverse keyboard stops across three member pages and three window sizes were unobscured. `IP_TEST_PWA=1 npm run test:e2e -- e2e/guest.spec.ts e2e/offline.spec.ts` passed all three Chromium cases. Asset, document, workflow and Compose configuration checks passed. Next use an extracted service build in hosted CI and recheck all three browser engines.

## 63 · Exercise packaged PHP, WebSocket and PWA assets in CI

Previous checkpoint `d53faed`.

* The live service job now runs `python3 scripts/package-service.py` from the exact checkout, checks SHA-256, revision and production-mode Composer metadata, and launches the CLI, HTTP and WebSocket services from that extraction. Use a private runtime directory and remove database and Redis secrets from the client test environment.
* Serve the extracted web build through `npm run preview -- --outDir` and compare the worker before running the browser cases. A local check against the 704003c package verified the archive and compared the served worker and guest shell byte for byte with the extracted files. The proxied health check reported ready. `actionlint`, `./scripts/check-docs` and `git diff --check` passed. Next inspect all six hosted jobs and repeat the [Debian archive checks](TESTING.md#check-a-packaged-service-on-debian) at the delivered commit. The real Windows 10 and 11 checklist, independent review and approved-host checks at the top remain open.

## 64 · Verify withdrawal and recovery during service interruptions

Previous checkpoint `0b43008`.

* Confirmed the branch still matched 0b43008 after resuming. All six jobs in hosted run 51839629050 passed, including the production service archive, four cases on each of Firefox and WebKit, full Compose with native receiver and Windows DPAPI. Locally verified all 269 source files against Git and the SHA-256 values of source, service and Windows ZIP archives.
* Rechecked the packaged service on fresh MySQL 8.4 and Redis 7 using restricted users, credential files, seven migrations plus a no-op, nginx and PHP-FPM. The three protocol tests, 49 live .NET tests, native 11-step scenario and all six Chromium tests passed. The pilot's 380 reads reached the six-worker limit. Device confirmation of Stop arrived in 165.6, 172.1 and 141.0 ms with 1, 6 and 9 overlapping reads. This is loopback evidence only.
* Added a kernel test with an unreachable cache socket. `cd backend && composer test` passed 56 tests and 5,328 assertions, including 130 assertions in the new case. The four expected connection failures were sanitized. PHPStan, `actionlint`, Compose configuration, `git diff --check` and the documentation check passed.
* Ran the new live recovery scenario against the extracted 0b43008 archive on a disposable Debian stack. Stopped the private Redis instance during two requests. Rejected new admission, revoked one visit, stopped the executing request and confirmed fallback delivery. Stop returned in 51.1 ms and the device observed cancellation after 585.5 ms. Recreated the empty cache and interrupted the private gateway process group during a fresh action. Startup cancelled it. Both late results failed, no action replayed and the next delivery and guest cancellation succeeded. Checked synthetic account and service cleanup.
* The [Compose wrapper](TESTING.md#cache-outage-and-gateway-recovery) rejected a run without the test opt-in. The hosted check has its own disposable project and runs last. Next inspect its result and refresh the review archives. Interactive Windows, expert review and host-specific checks remain open.

## 65 · Bound dependency lookups in the Compose gateway

Previous checkpoint `49f1f58`.

* Hosted run 51912571498 passed five jobs, including the four scenarios in each alternate browser. Compose passed the browser, desktop, tray and demo checks, then failed the new recovery step after 35.2 seconds. It timed out waiting for the update after revoking just one link. This was specific to the container run. The same test with local IP addresses had passed.
* A stopped Compose service loses its record in Docker DNS. Synchronous resolver waits can outlast the five-second desktop watchdog even with a shorter Redis connection timeout. In an isolated Alpine container without networking, a Redis CLI operation against a missing name took 20.03 s including resolution retries. Using `timeout:1` and `attempts:1` cut the same operation to 4.02 s. These CLI measurements illustrate the resolver behavior, not the gateway’s elapsed time.
* Set these options on the PHP containers and added elapsed diagnostics and an explicit live socket assertion to the existing test. No change to the watchdog, request deadlines or withdrawal checks. Checked the resolved Compose services with `docker compose config`, `node --check tests/recovery.mjs`, `actionlint` and the documentation check. Next inspect the hosted outage result before treating this as resolved.

## 66 · Preserve local safety at the desktop replay limit

Previous checkpoint `9e6582f`.

* A new unit test streamed 65,537 distinct delivery IDs through the real receiver state machine with a controlled transport and clock. The previous loop opened a second connection after the limit even though no future frame could pass. The replay set could also grow past its intended bound.
* Check the limit before admitting a new ID. On exhaustion close active work, stop opening sockets, show bilingual restart guidance and continue servicing HTTP safety commands. Keep all existing IDs across ordinary network reconnects. Unit tests use explicit clocks so a long synthetic run cannot make unrelated snapshots appear old.
* `dotnet test desktop/Interaction.Tests --filter FullyQualifiedName~ReplayCapacity` failed before and passed after the change. The solution built for both targets with no warnings or errors. Offline tests passed 48 and skipped two live cases as expected. With `IP_TEST_ORIGIN=http://127.0.0.1:5173`, all 50 passed against the previously packaged service, whose code is unchanged. The test host reported its usual private temporary directory fallback. `./scripts/verify-tray --playground` passed all modules and audio checks. `./scripts/verify-tray` passed the 11-step guest journey, outage and Stop in 49.7 s, followed by verified cleanup.
* Next verify the hosted Compose recovery run and unsigned Windows workflow, rebuild the review packages and check the delivered hashes. Actual Windows 10 and 11 acceptance and production preparation remain as described above.

## 67 · Exercise the reviewed service over verified loopback TLS

Previous checkpoint `9df8f42`.

* All six checks on 9df8f42 passed in run 51913366194. During the Compose cache outage four unavailable operations took 4,023 ms. Stop committed, the receiver observed it after 305 ms and the HTTP response completed after 1,010 ms. The worker restart left no replay. Windows run 51913366113 passed the installer, shell registration, exit, storage and preview checks. The seven-day unsigned Windows artifact is 17898263479.
* Rebuilt the source, service and Windows ZIP for that revision. All 271 source files matched Git and all three hashes verified. Repeated the three protocol checks, live receiver, native tray, six Chromium cases and recovery test with isolated storage, nginx and PHP-FPM. At nine overlapping reads, the receiver observed Stop after 172 ms. This loopback measurement excludes WAN and rendering time.
* Added the [optional TLS check](TESTING.md#https-and-secure-websockets-on-debian). It accepts only a local test fixture and loopback origin. It checks Host, HSTS, Secure, SameSite and HttpOnly cookie attributes, HTTP origin rejection and correct and incorrect WebSocket upgrade origins. It leaves machine trust untouched. Restricted the .NET live tests to loopback, disabled session redirects and checked the generated guest URL. The Playwright tests now also support secure loopback.
* Used the existing public test fixture from Debian's Go 1.24 source package. No certificates were generated. With `./scripts/verify-debian --release "$release" --tls-fixture "$fixture"`, all 51 .NET tests passed. The first Chromium attempt failed navigation when a private wrapper filtered the browser profile setting. Restored that test-only flag, retained certificate verification and passed all six browser cases and the real native tray scenario in 37.8 s. The separate HTTP rerun passed all 51 .NET tests. Each disposable run verified synthetic user removal.
* The .NET solution built without warnings or errors. `npm run typecheck`, 22 Vitest tests, refusal of a remote Playwright target, documentation, assets, Compose and workflow checks passed. Next extend the hosted Windows package test to the real service on a fresh runner using WSL 1. Actual Windows 10 and 11 acceptance, approved-host checks and independent review remain open.

## 68 · Add real Windows transport verification with a disposable backend

Previous checkpoint `c3e7aff`.

* Hosted service, Compose, desktop, browser, web and Windows package checks passed at c3e7aff in runs 51915497066 and 51915497108. The unsigned installer passed the offline smoke test. Restored the development frontend and verified the loopback health response.
* Windows Server 2025 runner images support WSL 1 and include MySQL 8.4. Added a one-day, checksum-verified workflow input built from our PHP image and the Redis 7 server, with no machine credentials. The [temporary service](WINDOWS.md#hosted-windows-service-check) uses a new WSL distribution and its own loopback MySQL directory. It supports the Windows build of the browser and the two live .NET transport scenarios without a public server.
* Used the PowerShell 7.6.11 parser and `sh -n` on these scripts. Verified refusal on a non-hosted machine and unit-checked the process launcher and exact secret pipe framing with a temporary child process. The Redis server binary uses musl and OpenSSL 3. Actionlint, local links and diff checks passed. The Alpine download host returned HTTP 403 here, including an authorized retry. The workflow reuses the established official Docker images.
* Next inspect the hosted Windows run and join the installed receiver to a real guest through Windows UI Automation. Interactive Win10/11, accessibility, independent security and approved-host checks remain open.

## 69 · Connect a browser guest to the installed Windows receiver

Previous checkpoint `c1420d8` on `develop/interaction-platform`.

* Resumed from the remote development branch. Hosted runs 51915977040 and 51915977051 passed all eight jobs. The WSL 1 service started and both live transport scenarios ran on Windows with all 51 .NET tests passing. Shell registration was verified. Explorer did not expose a visible item through UI Automation.
* Added a separate Playwright scenario in the Windows package job. The installed UI receives an anonymous browser message, checks pre-consent privacy, displays the actual text on acceptance and closes on revocation. A second link exercises a network cut, fresh delivery without replay and Stop in the invitation. Check HTTP 410, cancellation history, shell icon registration, restoration via second launch, Exit and removal. The private control pipe keeps credentials and message bodies out of command arguments and diagnostics.
* On Debian 13 used Node 24, PHP 8.4.27, .NET 10.0.405, MySQL 8.4.13 and Redis 7. The local Docker VFS layers initially filled the workspace during compilation. Recovered with the official image's extracted MySQL binaries and a separate Redis Compose service. `php backend/bin/migrate.php` twice, `composer test` (56 tests, 5,328 assertions), PHPStan, prune dry run, benchmark and rollback passed. The local Composer audit endpoint returned HTTP 403. The hosted audit at c1420d8 reported no advisories.
* The locked solution built both targets with no warnings. `IP_TEST_ORIGIN=http://127.0.0.1:5173 dotnet test desktop/Interaction.Tests --no-build` passed 51 tests. All three live protocol cases and `./scripts/verify-tray` passed with Chromium and a real receiver on Linux (29.4 seconds). Confirmed no test users remained. The browser build, 22 unit tests, updated TypeScript check, PowerShell parsing, actionlint, asset and diff checks passed. npm and NuGet reported no known vulnerabilities.
* Next inspect the new Windows job, address failures, repeat the packaged service checks and review remaining consent and recovery gaps. Manual Windows 10 and 11 checks, independent review and approved-host verification remain open.

## 70 · Identify the receiver window independently of UI Automation startup

Previous checkpoint `20355b4`.

* Hosted Windows run 51953817654 reached the first offline preview, then the new title lookup rejected the window owner before it could inspect the controls. The live test did not run. Check the visible window's process with Win32 and wait for an available UI Automation peer belonging to the same process before interacting. No fallback sends input to the foreground desktop.
* The first Linux offline run could not load the private PulseAudio protocol module. After adding its directory to the test library path, `./scripts/verify-tray --playground` passed all 13 modules, audio cancellation, offline Stop and Exit. PowerShell syntax, local links and diff checks passed. Next verify the hosted Windows package, then finish the individual Open Link permission cuts.

## 71 · Synchronize the Windows browser and installer

Previous checkpoint `11b4c01`.

* Hosted platform run 51954184089 passed all six jobs. In run 51954184061 the offline preview and full installation check passed, as did 51 Windows tests including live transport. The helper exited before the browser received confirmation of enrollment. No exception contents were printed.
* Wait for confirmation that the installed app and its icon are ready before sending any synthetic input. Corrected the missing hide signal for the next step. A rejected preflight and an error in the helper can now identify a source line without exposing form values. PowerShell parsing and the local refusal check (status 1 with a safe location) passed, as did TypeScript and diff checks.
* Next inspect the hosted handshake and complete the permission withdrawal checks.

## 72 · Withdraw one permission without replacing the guest URL

Previous checkpoint `b214114`.

* Added **Limit access** to current links in both languages and a subtraction-only PATCH to the existing endpoint. The server serializes withdrawals with admission and decisions. It cancels dependent work, including Surprise when its pool becomes too small, clears configurations, keeps other invitations and visits, and revokes an empty grant. A stale form cannot add permissions. Desktop, guest and owner snapshots converge on the reduced scope.
* The composer keeps drafts that are still authorized. If the selected type or a selected Surprise option is withdrawn it clears the selection and waits for an explicit choice. Picking a replacement automatically could have sent a different request under an already moving pointer.
* Ran the new backend cases against the prior handler, observed 422 on the new operation, then implemented it. On a separate MySQL schema and Redis database, `composer test` passed 58 tests and 5,685 assertions. `composer analyse`, OpenAPI regeneration (57 operations, 81 schemas), asset, link and diff checks passed. Tested foreign actors, stale tabs, disabled links, simultaneous guests, invalid identifiers, late decisions and cancellation during execution.
* `npm run build` and 23 Vitest cases passed. The mobile PIN guest test passed with Chromium and axe including the new dialog. The live `./scripts/verify-tray` passed on Linux in 36.6 seconds with one withdrawn invitation, preservation of a different draft and the same visit, network loss and tray Stop. No synthetic interaction remained in the live test database.
* Next verify the hosted Windows run, harden the browser heartbeat timeout and check visit-level history with multiple guests.

## 73 · Isolate the Windows PowerShell module path

Previous checkpoint `c88c59b`.

* Hosted platform run 51955097198 passed all six jobs. In the companion Windows run 51955097078 the second invocation failed at the combined file read and digest line, before the receiver started. The same setup passed the first check in Windows PowerShell. The second launch is via PowerShell 7 and Node.
* Let Windows PowerShell build its own module path instead of inheriting the PowerShell 7 path through Node. Kept SHA-256 verification mandatory, separated the two reads with literal paths and allowlisted diagnostics by error category. The offline preflight still rejects a non-hosted profile. Tested digest acceptance and rejection with a disposable file under a path containing spaces and brackets. PowerShell parsing, type checking, actionlint and diff checks passed.
* Next inspect the hosted job for confirmation. Continue the browser connection and guest history work.

## 74 · Verify Windows guest delivery and retire stale browser connections

Previous checkpoint `17be4a5`.

* Hosted Windows run 51955657630 passed both jobs. The installed receiver accepted a Chrome guest after approving the invitation, closed on revocation, recovered from an interrupted message without replay, handled Stop, restored via second launch, exited and uninstalled. This test took 22.0 seconds. Both live transport tests ran among 51 passing Windows tests. The shell returned a rectangle for the registered icon but UI Automation could not inspect its visual placement. The Windows 10 and 11 checklist remains open.
* Platform run 51955657660 passed all six jobs including Firefox, WebKit and the complete Compose journey. The previous platform run for `c88c59b` had been superseded. The unsigned installer is available with the successful workflow for seven days. The local artifact download returned HTTP 403, including on an authorized retry.
* Reproduced eight failures with a delayed socket close, suspended timers, network loss and invalid frames. The browser now marks the stream disconnected as soon as the watchdog expires or a frame fails validation. It detaches stale callbacks, rechecks elapsed time after sleep and before sending, and requires a fresh ticket and state. HTTP and WebSocket guest snapshots share a validator for session, scope, usage, limits, results and active requests.
* Built the production PWA. Type checks and 39 unit tests passed. Chromium passed the live guest, session, connection, automation and offline checks. The mobile guest retained a draft through a simulated offline period and the server received no submission until the guest chose to send it.
* Next make anonymous visit IDs useful in Safety Center and add a scoped timeline for a request without preserving the interaction text.

## 75 · Follow a request and end its guest visit

Previous checkpoint `7a3859b` on `develop/interaction-platform`.

* Resumed with the local and remote branch in sync. All six jobs in run 51957762493 passed. Verified the previous unsigned Windows ZIP with `sha256sum --check`. The real MySQL and Redis test stack was healthy and had no remaining test accounts.
* Added a participant-only timeline using the stored lifecycle events. One scoped query returns ordered transitions even in the same second. Sender views omit the receiver's current desktop label and visit details. History queries no longer select interaction configurations or delivery credentials. A missing request and another account's request have the same 404. The OpenAPI generator now describes 58 operations and 83 schemas.
* Added matching anonymous session references, keyboard-accessible request details, bilingual explanations and controls for cancelling a single request or ending the exact visit. Safety Center also opens the visits for each active link. All mutations use full IDs. Short references are display aids only.
* Reproduced the missing route with two new negative and live tests. The focused run then passed 5 tests and 979 assertions. Full `composer test` passed 60 tests and 5,971 assertions. PHPStan, Vue type checking, production build, 41 Vitest cases, link and diff checks passed.
* The guest privacy test mistook a Vite hash containing a two-character prefix for a credential. Replaced that check with full credential detection, guest API path restrictions and monitoring throughout a visit. The same build then passed. Retested the mobile guest journey with Chromium, two visits and keyboard focus restoration (24.4 seconds). Reviewed the Polish dark theme on 360 and 1280 pixel viewports and moved mobile status and date below the sender to avoid narrow wrapping. No horizontal overflow or axe violations in the checked request dialog.
* Next inspect CI on the development branch, make the older retained records reachable and verify recovery with the packaged service. Manual Windows 10 and 11 acceptance and independent reviews remain open.

## 76 · Keep browser test imports out of the service build

Previous checkpoint `44073e4`.

* The first clean `python3 scripts/package-service.py` run and the hosted Compose build both found TS2307 in the new privacy test. Only the complete checkout contained its helper under `web/e2e`. Moved that unit test beside the helper and added a Vitest pattern outside Playwright's discovery rules. The production input list stays unchanged.
* `npm test` passed 41 tests. Vue type checking and Playwright discovery passed. Prepared a separate loopback TLS fixture from the existing Debian Go 1.24 test data. Next rebuild from Git, verify the extracted bundle over TLS and check both hosted workflows.

## 77 · Browse retained request and security history

Previous checkpoint `a3f2887` on `develop/interaction-platform`.

* Platform run 51988000540 passed all six jobs, including the clean Compose build, Firefox and WebKit. Both jobs of Windows run 51987844357 for `44073e4` passed.
* Built the service from clean Git inputs with `python3 scripts/package-service.py` and verified the digest, revision and extraction (1,732 entries). Exercised this archive behind loopback nginx and PHP-FPM, using a local TLS test certificate, isolated MySQL 8.4 roles and a restricted Redis 8 ACL. Three runs of `scripts/verify-debian` covered 51 passing .NET tests including both live transports, the Linux tray and Chromium scenario (27.6 s), two guest scenarios and offline PWA checks. The host, HSTS, cookie and WebSocket origin checks passed. This was an isolated Debian rehearsal. No external deployment or systemd startup test.
* Added member-only request and security pages with directional and per-visit filters. The current safety summary remains active-first. History orders on immutable fields and excludes content and global event numbers. Migration 008 adds the account and timestamp index. Recovery after MySQL commits DDL now checks each column's sort direction.
* Applied migrations twice, then ran `composer test` (63 tests, 6,514 assertions), `composer analyse` (no errors), `node scripts/openapi.mjs` (60 operations, 86 schemas), `scripts/check-docs` and `git diff --check`. Negative and traversal cases cover cross-account readers, guests, devices, bad parameters, time ties, new writes and older pages. The rollback-only `php backend/tests/benchmark.php` measured 30 local service samples per case. Among 5,000 requests the first page took 0.96 ms median, 1.63 ms p95. After 4,500 entries the request page took 0.92 / 1.31 ms and audit took 0.33 / 0.52 ms. These timings exclude network and rendering.
* Next connect the two endpoints to Activity and individual guest visits, then verify mobile, keyboard navigation and stale reads. Windows 10 and 11, accessibility review and production recovery checks remain open.

## 78 · Follow one visit and browse older activity on a phone

Previous checkpoint `b75b722`.

* Added bilingual request filters, security log paging and a per-visit request list accessible from Open Links and Safety Center. The owner can get back to the same visit by keyboard. Page navigation moves focus to the heading. The address bar keeps the session reference and pagination state private. A change of page discards the previous response, including late failures from a pending refresh.
* `npm run build` and `npm test` passed (43 tests). The focused Chromium guest and rewards scenarios passed (30.7 and 12.2 seconds). Tested a live and a cancelled request on one visit, switching filters, Stop during a delayed read, moving through two security pages and resetting the filter. Two unit tests cover delayed reads when changing pages.
* Reviewed actual Polish dark mode displays at 320, 360, 1,152 and 1,280 pixels. No horizontal overflow in the checked views and no axe violations detected in the request and visit dialogs. Aligned narrow audit timestamps and retained the busy state during visit removal. The separate OpenAPI 3.1 validator passed on the generated document. Documentation and diff checks passed.
* Next inspect the hosted browser results and strengthen the Windows fallback when Explorer is running but has lost this process's notification icon. Keep physical gestures and actual Windows 10 and 11 acceptance separate from hosted checks.

## 79 · Verify both security pages regardless of worker speed

Previous checkpoint `a915ab4`.

* All six jobs passed on `b75b722`. Service run 51989972015 then reported a timeout at `rewards.spec.ts:52` on the extracted bundle. Registration and both opt-in events can share a timestamp. Within that second the registration comes first and can be on page one. The earlier test incorrectly assumed it must be on page two.
* Compare both pages with the independent activity summary for this small fixture. Require the exact event count, one registration, all 18 new point references and matching reference multiplicities. No delays or quota changes. The Chromium rewards scenario passed locally in 22.3 seconds. `npm run typecheck` passed. Next rerun the full hosted suite with the Windows registration fix.

## 80 · Reopen the dashboard if Windows loses the icon

Previous checkpoint `8e39fd9`.

* The presence of Explorer's taskbar and the requested visibility flag did not prove that the receiver had a registered icon. Check the icon bounds on the receiver's own UI thread before hiding and while hidden. On loss, show the dashboard and local controls first, then attempt registration again. Documented the Windows Forms ID assumption and safe behavior when the check fails.
* The isolated hosted test now removes the installed receiver's icon registration while hidden and requires the visible safety controls and icon to return. The package workflow uploads review binaries only after the installed live browser test has also succeeded. Added dependent browser helper paths to the workflow trigger.
* `dotnet build desktop/Interaction.slnx -c Release --no-restore` succeeded for both desktop targets with no warnings. Ran all 51 .NET core and live tests on loopback with zero skips. Parsed the installer script and compiled its C# interop with PowerShell. Actionlint, document and diff checks passed. These checks do not execute the Explorer APIs.
* Next verify recovery in Windows CI, inspect all browser engines, and exercise the service's backup and recovery process using synthetic data on an isolated local stack.

## 81 · Recover a private database without restoring old access

Previous checkpoint `8a23432` on `develop/interaction-platform`.

* Confirmed both hosted workflows. Run 51990500181 passed all six platform jobs, including the formerly failing security page case and both additional browser engines. Run 51990500120 passed the installed Windows recovery check, 51 live and core tests and the 27.5 s installed guest journey. After dropping the receiver's icon, the hidden dashboard, controls and icon returned. The workflow uploaded the unsigned package after the live check. Physical gestures and Windows client editions are still unverified.
* Added the offline recovery mode, explicit target check, inspection, resumable permission withdrawal and bilingual history entries. The API and gateway reject restore mode. Restored bearer credentials, grants, PIN hashes and pending invitations are invalidated. Paused accounts retain their reconciled history, saved flows and points. Added both maintenance commands to the archive verification list.
* Ran `composer test` (65 tests, 6,726 assertions), PHPStan (no errors), `npm run build` and 43 passing Vitest cases. Checked PHP syntax, documentation links and diff whitespace. The local and remote branch heads matched after the environment change.
* The external MySQL package index returned HTTP 403. The available MySQL Shell 8.4 lacks binary log export. Used built-in MySQL 8.4 file and position replication with a quiescent synthetic source. Two private instances and separate caches started with generated credentials. `scripts/verify-restore` encrypted a snapshot with age, rejected truncation, replayed newer deletion, block, password and ledger changes, and confirmed withdrawal with real service methods. A second 33.3 s rehearsal interrupted the second account at the audit write. Its transaction rolled back, the first remained committed, and the retry plus repeat produced four events for the four surviving accounts. Synthetic instances and keys were removed.
* Next repeat with the committed service bundle, confirm the platform checks, and verify usage and withdrawal under concurrent traffic. An approved host, protected offsite log retention, disaster recovery targets and independent review remain outstanding.

## 82 · Verify simultaneous withdrawal on several devices

Previous checkpoint `93e8379` on `develop/interaction-platform`.

* Hosted run 52023169961 passed all six checks. Rebuilt and verified the service archive from the previous checkpoint. The 34 s encrypted restore rehearsal using the extraction passed, including rollback of the interrupted transaction and safe retry.
* Added the same live race to `node --test tests/realtime.mjs` and `node --test tests/pilot.mjs`. Three requests were executing on independent devices when a device sent Stop alongside six more guest submissions. All nine visitors lost access, all three timelines ended in cancellation and the other devices could neither complete stale work nor use a stale safety revision. No extra registration, elevated limit or bypass of consent.
* The direct protocol suite passed (last affected receiver snapshot 208.2 ms). The pilot with Vite passed (154.0 ms). Migrated the disposable packaged database through 008 and repeated with verified HTTPS and WSS via nginx and PHP-FPM (66.6 ms). In the latter run, p95 reads took 12.9, 15.4, 36.4 and 36.2 ms at concurrency 1, 3, 6 and 9 respectively. Last observed Stop during overlapping reads took 180.5 ms to reach the receiver. Single-machine measurements do not establish a production budget or a worst case.
* Both .NET Debug builds succeeded. Passed all 51 .NET tests and the 36.0 s native Linux guest and tray journey against the extracted service via the TLS harness. Verified zero remaining accounts in both test databases. Documentation links, JS syntax and diff checks passed.
* Next extend the installed Windows journey to exercise a reduction of the permissions on a live link. Review older guest visit availability, capacity and withdrawal under failure. Windows 10 and 11 and an approved host still require independent checks.

## 83 · Exercise a narrower live link in the installed Windows receiver

Previous checkpoint `153eaaf`.

* Extended the installed journey with an executing message and a second permission. The browser owner removes message access, the original guest retries the now-disallowed request directly, then offers the remaining reaction. The script must observe withdrawal, the same authorized visit, a 403 and an actual decline on the receiver. Verify both kinds and all five terminal states independently of timestamp ordering.
* Ran `npm run typecheck`, the PowerShell parser, document links and diff checks successfully. No Windows UI was available in the local Linux environment. Next inspect the hosted Windows run and both platform suites. Physical shell gestures and human Windows client acceptance remain open.

## 84 · Browse retained links and visits while keeping active sessions visible

Previous checkpoint `8c4e646`.

* Hosted platform run 52024294684 and Windows package run 52024294701 passed. The installed browser journey including partial withdrawal and decline took 29.3 s. The workflow uploaded unsigned artifact 17941691901. Also ran all six Chromium scenarios against the prior `93e8379` archive via nginx, PHP-FPM, verified HTTPS and WSS. All passed. Removed test accounts and stopped the private services.
* Preserve v1 summaries for old clients. New current and paged views cover the retained records beyond 200 links or 100 visits. Reuse an exclusive creation-time and ID cursor with the participant history. In a single database read, pin all open visits before each page of ended visits. Member queries no longer select secret digests or PIN hashes. Added the guest creation index in 009.
* Applied migrations twice with a clean second pass. Tested 208 private links, 125 ended visits, the older active visit on every page, same-second ties, loss of a visit, role isolation and malformed cursors. Regenerated the 60-operation OpenAPI contract. The independent validator passed. PHPStan flagged two non-exhaustive string matches. Narrowed the input to the supported view names, then passed all 68 PHPUnit cases (7,240 assertions) and PHPStan.
* The isolated benchmark rolled back its sample. With concurrent QA traffic the median of 30 reads of the page after 4,500 of 5,000 records was 3.14 ms for links and 4.67 ms for visits. These figures are local only. Next ship the bilingual navigation and test keyboard, small-screen and live invalidation paths against the updated backend.

## 85 · Navigate older visits and withdraw from the same page

Previous checkpoint `de83502`.

* Links, guest visits, request timelines and the security log now share navigation and keyboard focus handling. Switching filters clears earlier cursors. The dashboard and Safety Center use the current-only query. No private history is stored in the URL or browser storage.
* Ran the production build and all six Chromium browser scenarios on the current service, including the delayed visit list across Stop. Ran TypeScript checking and all 44 Vitest cases, including cross-filter cursors and stale responses. All passed.
* Ran `cd web && IP_TEST_PAGED_HISTORY=1 npm run test:e2e -- e2e/history.spec.ts` separately. The test used 27 real visits and one owner, with 26 ended sessions. At 360 × 760 it passed the axe check, opened a request and returned via the keyboard, ended the active visit on page two and verified loss of access. Confirmed no test accounts or visits remained. No rate limits were changed.
* Next try the registered notification callback and real contextual commands against the isolated installed Windows package. The shell's physical gestures remain manual.

## 86 · Exercise the installed receiver's menu independently of Explorer visibility

Previous checkpoint `9a73b91`.

* Extended the disposable Windows check using the notification callback documented in the packaging notes. It checks the process and icon owner before exercising the receiver. A simulated callback must restore the minimized application or open its actual menu. UI Automation targets the installed process only. The offline test covers Pause, Resume, Settings, Open and the disabled status item. The online test also checks link controls, Stop during execution, restoration and Exit.
* Parsed all three PowerShell scripts, compiled the C# interop and passed `npm run typecheck`, documentation and whitespace checks on Linux. No physical shell actions were performed. Next inspect the actual hosted result and retain the distinction between simulated shell callbacks and human Windows acceptance.

## 87 · Reserve PHP capacity for urgent safety actions

Previous checkpoint `0be8cac` on `develop/interaction-platform`.

* Hosted platform run 52025939353 passed all six checks. In Windows run 52025939237 the registered double-click callback and offline menu commands passed. The online journey stalled at `windows.spec.ts:75` after the menu disabled links. A fast Enable gesture could precede the matching socket revision. The server kept links suspended. Address this before accepting the package.
* Rebuilt, verified and migrated the extracted service. Added six concurrent enrollments during live Stop to the isolated pilot. With one PHP-FPM pool the receiver took 2,179.0 ms to see Stop. With the new dedicated queue it took 240.3 ms. Both private pools enforce the same policy and use one front controller. The withdrawal queue can fall back to the regular socket on connection error.
* The first fallback rehearsal verified both deliberate disconnections but a third pilot inside the source's five-minute window hit HTTP 429 on enrollment. The account was removed. Documented the required quota window. After resuming the environment and checking database state, repeated `./scripts/verify-debian --tls-fixture "$fixture" -- env NODE_EXTRA_CA_CERTS="$fixture/cert.pem" node --test tests/pilot.mjs` with a fresh window. Both disconnections, authenticated fallback with exactly one revision increase, all measurements and the nine-visit race passed. Observed 73.6 ms HTTP and 194.9 ms to the receiver during enrollment, 225.7 ms to the last of three active receivers in the separate race. These are local samples.
* Next fix the desktop opt-in timing, re-run the installed Windows journey and verify the two-pool configuration from a committed bundle. Both pools share database, CPU and operating system capacity. Local withdrawal remains essential.

## 88 · Wait for the displayed safety state before resuming

Previous checkpoint `2a6febc`.

* Corrected the Enable race from run 52025939237. A new opt-in now requires a fresh socket snapshot at least as recent as the last confirmed safety response. A queued button or tray command carries its original action and revision. A late confirmation cannot remove a newer local veto or cross a connection generation. Pause, suspend, emergency Stop and Exit stay available offline. The installer check waits for the selected item to be enabled.
* Ran `dotnet build desktop/Interaction.slnx --no-restore` for both targets with no warnings, all 46 receiver tests and all 53 .NET cases including live TLS delivery through the local Debian fixture. Parsed the three PowerShell scripts and compiled the Windows interop. The first native TLS check ended with an xdotool search error. No fixture accounts remained. Made window polling tolerate an absent popup, recorded tray stages without logging UI content and ran `cd web && npm run typecheck`.
* Repeated `./scripts/verify-tray` against the real loopback development API, gateway, Vite production preview and Xfce. Passed in 52.7 seconds including the two tray stops, offline warning, reconnect, restore and actual process exit. Next verify the installed Windows package on a hosted runner and repeat the native TLS journey from a fresh bundle.

## 89 · Bound public visit churn across sources and respect the retry window

Previous checkpoint `f922aa8` on `develop/interaction-platform`.

* Hosted platform run 52081366206 passed all six jobs. Windows run 52081366226 produced [the unsigned installer and ZIP](https://github.com/andret2344/interaction-platform/actions/runs/52081366226/artifacts/17964603307) from that revision. All 53 core and transport cases passed. The installed browser journey took 32.2 seconds. It included Disable then Enable from the tray, Stop during execution, restore by simulated double-click and Exit from the live menu. Physical overflow, visibility and gesture checks are still manual. Also built and checked a separate local ZIP with `python3 scripts/package-windows.py` and SHA-256 verification.
* Two new PHP cases initially returned 201 instead of 429 when a guest repeatedly left a public link. Each URL now admits up to 30 visits in a rolling minute and 180 in a rolling hour across IPs. The same owner lock serializes new visits and revocation. A failed admission writes no visit or audit record. Earlier visits, other links and safety controls remain usable. The guest panel clears the PIN, shows a local retry time in either language and waits for explicit action.
* Passed `cd backend && composer test && composer analyse` on isolated services with 70 cases, 7,570 assertions and no static errors. Ran `node scripts/openapi.mjs`, the independent OpenAPI validator, asset and documentation checks, `cd web && npm run build && npm test` with 53 passing web tests. After restarting the gateway, ran `IP_TEST_PAGED_HISTORY=1 npm run test:e2e -- e2e/history.spec.ts`. In 72.3 seconds the test opened 30 visits, observed a denied 31st, checked the Polish gate and axe, withdrew the active visit by keyboard, waited for real re-admission and verified exactly one manual retry. No account or visit remained.
* Next verify the newly assembled service archive, two private PHP queues, recovery procedure, full TLS browsers and native client. Check the hosted result before handoff.

## 90 · Exercise a remembered Windows enrollment across Stop, relaunch and removal

Previous checkpoint `81bcfbb` on `develop/interaction-platform`. Hosted run 52081965541 passed all six checks.

* Built the committed production-dependency service archive with `python3 scripts/package-service.py` and verified all 1,743 entries, SHA-256 and revision. Ran migrations twice with the migration login and the cleanup dry run with the app login. Both migration checks reported current. No rows needed cleanup.
* With that extraction, ran `./scripts/verify-debian --release "$release" --tls-fixture "$fixture"` and the three documented clients. The native tray passed in 39.2 seconds with real HTTPS and WSS. All 53 .NET cases passed with no skips. Both private FPM disconnection checks passed. The pilot recorded 52.4 ms for Stop over HTTP and 340.2 ms to the receiver during six parallel enrollments, and 85.6 ms to the last of three active receivers with nine visits. These are local observations. The `./scripts/verify-restore --release "$release"` check passed with encrypted recovery, replay, interruption and credential quarantine.
* Extended the disposable Windows check to exercise a previously untested combination. After opting in to remembering the device and exiting, resume the account remotely. The relaunched receiver should connect without a second enrollment and still cancel a fresh request under the local veto. Removing the device should clear the protected credential, retain pause and return to sign-in after the next restart. The script now shares the installer's cleanup scope across process replacements.
* Parsed all three PowerShell scripts, compiled the interop and passed `npm run typecheck`. Next inspect the hosted Windows run and finish the full Chromium check through the TLS release fixture after the normal registration window expires.

## 91 · Make the desktop enrollment test independent of window position

Previous checkpoint `9d3fb75`.

* Hosted Windows run 52082429839 passed with the [installer and portable ZIP](https://github.com/andret2344/interaction-platform/actions/runs/52082429839/artifacts/17965840021). All 53 core and transport cases passed. The installed browser scenario took 40.7 seconds including the fourth guest, cancellation by the local veto, remembered enrollment, remote removal and two restarts. The physical shell item was still unavailable through UI Automation.
* In platform run 52082429619 five jobs passed, but the Compose test timed out waiting for the Linux enrollment. The driver used absolute screen positions after a restore. Inspected the empty form in the private X11 fixture and changed input to target the restored client area. The check now moves the dashboard on purpose, confirms focus and the public Connect button before typing, verifies both selected permissions and uses the window manager close command.
* Ran `./scripts/verify-tray` on the real development stack with this deliberate move. The native journey passed in 41.5 seconds and the temporary account and requests were removed. Also passed `npm run typecheck`, documentation and whitespace checks. Next verify the hosted Compose run and retain the tested service archive alongside its checksum.

## 92 · Retain the tested service bundle for review

Previous checkpoint `4ed38d9` on `develop/interaction-platform`.

* A successful service job on a development branch can now retain the tested archive and checksum for seven days. It compares the digest with the pre-test value, verifies the full revision and uploads only the two named files. No service is deployed and no release is published. Updated the setup guide with instructions for checking the inner archive.
* Ran `actionlint`, verified the checksum comparison and revision extraction locally, and checked a clean Git archive of the preceding Windows test revision. All 304 source files matched the Git tree. Separate fresh extractions passed the two initializers twice and `docker compose config --quiet`. Verified the local portable ZIP with 303 entries, the x64 GUI header, both bundled runtimes and notices. Independently checked production-only Composer metadata, archive paths and application files in the 1,743-entry service tarball.
* Next inspect the hosted workflow, finish the verified HTTPS and WSS browser checks and assemble the final review files. No deployment, distribution license or signing decision has been made.

## 93 · Review handoff

The tested revision is `59fff5f` on `develop/interaction-platform`. The branch head can include this final documentation update. The implementation and the prepared artifacts are unchanged.

* All six checks in [platform run 52083098227](https://github.com/andret2344/interaction-platform/actions/runs/52083098227) passed. This includes the corrected Linux enrollment after moving the window, real guest and tray behavior, recovery, Chrome, Firefox and WebKit. The [service artifact](https://github.com/andret2344/interaction-platform/actions/runs/52083098227/artifacts/17965323419) matched the locally built tarball byte for byte. Its SHA-256 is `d0a985b1e1169ca41e095a3c2ef204ef33af0a79d21756f2a5891289fc017578`.
* Checked the fresh extraction, ran the migrations twice and used the HTTPS and WSS procedure from [Testing](TESTING.md#https-and-secure-websockets-on-debian) with `IP_TEST_TLS_CHROMIUM=1` and `IP_TEST_PWA=1`. All six browser scenarios passed, including rewards, guest withdrawal and offline caching. The two intentional FPM disconnect checks passed. No test accounts, visits or interactions remained. The gateway was stopped.
* Both jobs in [Windows run 52082429839](https://github.com/andret2344/interaction-platform/actions/runs/52082429839) passed at `9d3fb75`. There were no later receiver or installer source changes. The [unsigned installer and portable ZIP](https://github.com/andret2344/interaction-platform/actions/runs/52082429839/artifacts/17965840021) and service artifact have seven-day retention. The source and rebuild instructions remain in Git.
* Verified the clean source ZIP against all 304 tracked files, initialized separate extractions with PowerShell and the shell script twice, and checked Compose configuration, service contents, portable ZIP, documentation links, whitespace and workflow syntax. No application changes were needed.
* Next complete the [human Windows acceptance matrix](TESTING.md#windows-10-and-11-acceptance), real mobile and accessibility review, and independent security and deployment checks in the [pilot roadmap](ROADMAP.md). No signing, release publication, licensing decision or external deployment has been performed.

## 94 · Central service and native sign-up

Previous checkpoint `cbe6c3d`.

* Started the new centralized iteration on the dedicated development branch. Embedded a single production HTTPS origin, required the service to match it, removed endpoint fields and retained the encrypted origin check. Debug and unsigned review binaries are restricted to loopback. Updated the two installed-receiver drivers to select their disposable proxy at launch.
* Added atomic account plus device registration without browser credentials, sign-in and registration in the same bilingual form, an editable computer name, OS language, default Windows DPAPI persistence and opt-out. Reused the password policy, rate limit and default-empty scope.
* Both target builds passed. Linux ran 52 core tests and 11 preference tests, with 2 live and 4 Windows-only tests skipped. Verified the new form in an isolated X11 window. OpenAPI generation, validation, documentation and whitespace checks passed. The full PHP suite is running. Installed Windows and live authentication are still to be checked on this revision.
* Next implement verified email, recovery, session revocation and shared invitations. Manual-approval grants from the earlier model will need fresh opt-in before automatic execution.

## 95 · Email verification and recovery across both clients

Previous checkpoint `21ca802`.

* Added optional recovery email on both registration paths, password-protected updates, purpose-bound single-use codes, rate limits, uniform recovery requests, password replacement and sign-out everywhere. The private development sink cannot send externally. Added service worker configuration, retention and restore quarantine. Removed the web guide’s obsolete server-address step.
* The previous checkpoint passed PHP tests (71 tests, 7,669 assertions) and PHPStan. Applied migration 010 twice. New PHP suite passed (75 tests, 8,031 assertions) and PHPStan was clean. First logout test used an undeclared link input. Corrected its fixture and reran the full suite. Live .NET passed 54 tests including native registration, browser sign-in, device identity, real sockets and all modules. Web typecheck, production build and 53 Vitest tests passed. Real Chromium on loopback exercised account setup, isolated email verification, sign-out everywhere, recovery, new password login, Polish locale, mobile controls and accessibility. Checked OpenAPI, Compose, actionlint, local links and whitespace.
* A real production mail domain and relay, Windows authentication and physical devices still require verification. No external messages or deployment. Next add Friend Links, shared groups and indefinite Open Links.

## 96 · Friend and Group Link services

Previous checkpoint `5cd1040`.

* Preserved the native authentication work on the dedicated remote branch. Added invitation previews and explicit, rate-limited joins, transactionally counted usage limits, permanent and expiring invitations, revocation and role checks. Shared groups coexist with existing private lists. Group scope binds the exact current members, independently checked on submission, snapshot and execution. Removal and blocking stop active work. Included quarantine and retention updates.
* Ran migration 011 twice, all 79 PHP tests (8,707 assertions) and PHPStan. The HTTP contract covers all 78 operations. Chromium exercised full account recovery with a private mail sink on 5cd1040. Its hosted service and desktop checks passed. The Windows transport suite reached its cumulative 45-second test budget after multiple live catalog round trips. Extended the suite budget while preserving all per-call timeouts and assertions. Replaced an unreliable Linux sign-in button OCR probe with the visible form heading. Local tray rerun is still under investigation.
* Next finish browser invitations, sharing and group administration, then Open Link lifetimes and receiver automatic execution. No new build is approved for release.

## 97 · Browser invitation and shared-group journeys

Previous checkpoint `aa0b7e9`.

* Added fragment-first invitation capture, a bilingual join page, sign-up and sign-in return paths, dismiss, one-time copy and system sharing, invitation management and shared-group controls. The permission editor lists actual participants and selected device, with no blanket access for future joiners. Shared grants appear as individual targets while private lists retain atomic fan-out.
* Production web build including typecheck passed. The two-browser Chromium test created a Friend Link, registered from its landing page, confirmed no implicit acceptance or permission, checked the exhausted state, joined a shared group, selected a device and revoked access, then exercised the original friend, private list and blocking path. It passed, including mobile accessibility and credential-leak assertions. A full real Linux X11 tray test also passed against the new login after restarting the gateway with the current service.
* The hosted Windows package run on 5cd1040 stopped on the aggregate transport timeout. Rerun the revised harness. Next support indefinite and count-limited Open Links and migrate consent.

## 98 · Permanent and count-limited Open Links

Previous checkpoint `9aa3849`.

* Preserved permanent access as a nullable expiry and introduced a cumulative usage counter. Only admitted submissions consume a use under the owner lock. Even the final interaction remains observable and cancellable. The guest visit, live credentials and every interaction remain time-limited. Browser sharing supports no expiry, optional total uses and the existing PIN and traffic limits.
* Reapplied migration 012 on the test database. Corrected a numeric conversion in the owner listing and a test device missing the intended type. Passed 81 PHP tests with 8,908 assertions, PHPStan, the production web build, 54 Vitest tests and real Chromium mobile guest access, PIN, invalid payload and revocation. Both workflows passed on 9aa3849, including the hosted Windows package smoke test.
* Next switch the consent contract to automatic delivery and replace manual invitation assertions while preserving replay and race coverage.

## 99 · Grant-based delivery on device protocol 2

Previous checkpoint `dcd997a`.

* Current scope now constitutes consent. The browser explains automatic starts before grant or link creation. These writes declare the delivery mode and bind the safety revision the owner saw. Device ticket requests and snapshots require protocol 2. Migration 013 withdraws development grants and ends in-flight work under the previous design. The owner confirmed there are no existing users to transition.
* A fresh local grant triggers claim and start. The renderer waits for matching current socket and HTTP evidence, validates the local allowlist again and never takes focus. Each effect is bounded, visible and dismissible. Task completion and user-selected quiz answers remain real interactions. Removed the old per-interaction approval step in both native drivers and retained tests for invalid grants, mismatched state, dropped heartbeats, withdrawal and late responses.
* Migrated twice on both isolated databases. After updating a missed device ticket fixture, 82 PHP tests with 9,130 assertions and PHPStan passed. Passed 57 .NET tests including live service coverage, the Linux desktop build, typecheck, production web build and 54 Vitest tests. The X11 driver initially missed the separator in the new title. Matching the two title words independently fixed it. The real tray scenario passed automatic display, permission narrowing, revocation, disconnect, simultaneous windows, offline Stop, reconnect, restore and exit. Windows execution pending. Both hosted checks passed on dcd997a.
* Next enforce a per-device stop across remote account changes and add per-device availability while keeping safety controls reachable.

## 100 · Server-side emergency locks and device availability

Previous checkpoint `196aa66`.

* Added per-device control rows and a receiver-only availability endpoint. Away allows delivery. Do not disturb and Offline reject delivery and stop running work on the chosen computer. Emergency stop locks every enrolled receiver, including disconnected devices. An account resume leaves each receiver locked until that device independently releases it. Open Links require a separate release. Shared-group and individual permissions expose the chosen device state.
* Applied migration 014 twice to both local databases. Four targeted PHP tests passed (1,284 assertions), then all 83 tests (9,402 assertions), PHPStan and all three real WebSocket tests passed. The three-receiver scenario confirmed isolation and no replay after account resume. Updated Windows restart assertions to require refusal even for a direct submission after a remote account resume.
* The owner clarified that sign-in and registration should have no permission choices. Next remove the input from the native and service authentication contracts entirely. Verify a separate, post-login decision for each computer and connect the new availability controls.

## 101 · Sign in first, choose permissions later

Previous checkpoint `7d8fbac`.

* Removed all interaction choices from desktop registration and login. The API rejects a permissions field on either operation. The app supplies a localized default device name. A separate Permissions panel supports keyboard navigation (Ctrl+P, Ctrl+S). Restrictive availability takes effect locally before synchronization. The dashboard, both trays and the browser directory show the four modes.
* Passed 83 PHP tests (9,827 assertions), PHPStan, 62 .NET tests including live service checks, 11 portable Windows integration tests (4 native skips), both desktop targets, web build and 54 Vitest tests. The X11 run timed out during an overlapping build. Added explicit milestones and time for slow hosts. The repeat passed in 67 seconds, including empty initial permissions, choosing two types in the separate panel, delivery, withdrawal, Stop during outage, reconnection and tray Exit.
* Updated the Windows dismissal test to check cancellation after automatic start. The earlier CI receiver completed the lifecycle but still expected a pre-start rejection in history. Awaiting the new hosted run. Next, add account actions to the signed-in desktop and reusable permission presets.

## 102 · Native account session with a bounded receiver role

Previous checkpoint `f3598bd`.

* Each native password exchange issues two independent secrets. The existing receiver authorizes local policy, decisions and transport. A second account session authorizes specific social, account and sending routes. It cannot deliver or grant on a different computer. Revoking the enrollment ends both roles. Updated OpenAPI, the native transport and protected settings tests.
* Direct and private group submissions now carry a short-lived source session association and inherit its deadline. Session deletion stops matching work and final transitions erase the association. Added real authorization and mid-execution isolation tests.
* Migration 015 was rerun on each local test schema. Passed 13 authentication and contract tests, 2 new credential tests, PHPStan, 62 .NET tests including live transport and 11 portable Windows tests. Four Windows tests require Windows. Hosted f3598bd still running. Next add detached preset editing and minimal abuse reports.

## 103 · Reusable permission presets and recipient reports

Previous checkpoint `3450a11`.

* Added private, revision-checked templates with no relationship to active grants. Web Settings manages them. Grant editors for friends, selected group members and Open Links copy available types into a draft and require another deliberate save. The API accepts only explicit scopes. Reporting a received interaction records a reason without its content and stops only the relevant guest visit, flow or request. Reports expire with the retained record.
* Migrated both test schemas twice. Passed 87 PHP tests (10,404 assertions), PHPStan, 55 Vitest tests, typecheck, production build and three Chromium scenarios. Verified creation and use of one template for all three targets, stale edits, separate grants, reporting and visit isolation. Both hosted checks passed on f3598bd including the installed Windows tray smoke test. Next integrate the same contracts into the native dashboard.

## 104 · Native account transport

Previous checkpoint `c612d6d`.

* Added validated native views of the account, sessions, grants, shared groups, visits, invitations, presets and activity. Kept routes fixed and verified that returned invitation URLs match the expected service, exact fragment type and route. User-provided identifiers cannot change API routes. The control client cannot use an account credential as a delivery token.
* Core built without warnings. Six targeted tests passed including URL rejection, redirects, authorization receipts and a live native scenario. The real client created a group, issued and revoked invitations, shared a permanent Open Link and verified that editing a preset did not change it. Next use the transport in the desktop shell.

## 105 · Desktop home and permission administration

Previous checkpoint `ce4795d`.

* Simplified the authenticated dashboard around availability, quick sharing, active interactions, friends and groups. The signed-out shell hides all account and permissions panels. Added native contacts, group roles, grant editing with templates, invitation and Open Link management, visit termination, reports, blocking, account activity, renaming and remote revocation. The catalog editor only sends when opened with an explicit target. Playground has no sender. Muting notifications by interaction type leaves access, tray and safety untouched.
* Both desktop targets built without warnings. The isolated X11 and Chromium receiver test passed in 73 seconds including stop, restore, withdrawal, session recovery and exit. Reviewed actual Avalonia captures of dashboard, people, activity and the scoped Open Link editor. The settings suite passed 12 tests on Linux with 4 Windows-only skips. Both hosted checks passed on ce4795d.
* Resumed after the environment paused. Confirmed the remote head and the locally completed UI tests before restarting the test-only services. Next implement system appearance and monitor-aware restoration with DPI coverage.

## 106 · System appearance and monitor-aware restoration

Previous checkpoint `e0ea4b2`.

* Default to the operating system theme in both clients. Avalonia keeps live controls and interaction clocks during theme changes. Store window size in device-independent units and monitor-relative position. Recheck work areas on restoration, DPI changes and display removal. Set Windows Per-Monitor V2 before creating any windows.
* Passed all seven geometry tests, 12 portable Windows settings tests (four native skips), both desktop builds, web build, 55 Vitest cases, the Chromium theme checks and five real Avalonia scale tests. The first overlay probe targeted Sound. Adjusted its location and reran all five scales successfully including dark/system switching, Overlay, Message, tray restore and restart. PowerShell syntax checked.
* Both hosted checks passed on e0ea4b2. The current installer test adds Windows DPI context and window placement assertions. Physical mixed-DPI displays and Windows theme switches remain in the manual matrix. Next complete global emergency Stop, installer defaults and URL handling.

## 107 · Optional system emergency shortcut

Previous checkpoint `cdf2c9f`.

* Added an off-by-default Windows shortcut with three fixed combinations in Settings. Register only the chosen key with Windows and dispatch Stop through a message-only window. Preserve the existing registration on a conflict, surface startup conflicts and release the shortcut on disable and Exit. No keyboard hook, raw input access or recording.
* Both desktop builds passed. The preference suite passed 17 tests on Linux with four Windows-only skips. PowerShell syntax passed. The full Playground and browser-driven tray runs passed on cdf2c9f, including cancellation, reconnection, offline emergency Stop and Exit.
* The hosted installed test now checks shortcut availability, conflicts, changing registration, a simulated hotkey notification during a preview and release. A physical combination with an unrelated app focused needs Windows. Next implement fresh-install startup defaults and the installation tests.

## 108 · Per-user startup, opt-out and reinstall

Previous checkpoint `094312c`.

* Marked the desktop and web review build 0.2.0. Inno Setup now discloses a checked sign-in task in English and Polish. The application starts in the tray for Windows sign-in. Ordinary launch behavior is independent. Settings and uninstall recognize only the owned executable command. Reinstall uses the current startup state. Portable copies require an explicit choice.
* Updated both installed Windows scenarios. Check the version and Start menu shortcut, startup on and off, protected settings across in-place reinstall, sign-in startup, resumed sessions, persistent Stop and owned cleanup. This supersedes the earlier requirement to leave startup off on a fresh install.
* Both target builds passed with zero warnings. All 18 portable preference checks and real tray restart tests at all five scales passed. Four Windows-specific tests skipped here. Both PowerShell drivers parse. Both hosted checks passed on cdf2c9f including installed window DPI awareness and restored position. The updated installer and shortcut tests await Windows CI. Next add short-lived invitation handoffs.

## 109 · Explicit Windows version resources

Previous checkpoint `dd56680`.

* Windows CI built the new setup and found a mismatch comparing the file version strings before exercising startup. Define both numeric and text setup versions explicitly. Check both numeric resource fields and displayed text for setup and the installed executable. Report the individual file and actual version on failure.
* Verified 0.2.0.0 in the compiled application assembly and project-derived PowerShell expectation. The driver parses. The prior hosted installer on cdf2c9f passed. This new check and the remaining Windows steps need a fresh run.

## 110 · Verify padded setup version fields

Previous checkpoint `be772ca`.

* Hosted Windows verified that both numeric resources equal 0.2.0.0. The comparison failed on trailing spaces in Inno Setup's fixed-width FileVersion text. Ignore trailing padding and retain strict comparisons of all four numeric parts and the complete displayed value. PowerShell syntax passed. The rest of the installer checks must run again.

## 111 · Optional invitation handoffs from the browser

Previous checkpoint `b4c413f`.

* Added short-lived one-use desktop launch codes, explicit account acceptance tickets and guest aliases. The guest must already have obtained a valid visit, including any PIN. Redis stores only references behind token digests. Both clients share the visit, caps, history, revocation and expiry. Extended the contract and negative tests. The browser asks before offering a native protocol link. It retains all browser functionality after dismissal or an unavailable handler.
* Passed 91 PHP tests (10,921 assertions), PHPStan, OpenAPI validation, 56 Vitest checks, web typecheck and production build. Three Chromium scenarios passed, including simulated unavailable handler, no credential in storage or request URLs, registration from a Friend Link and anonymous PIN entry.
* Next wire the fixed protocol into the installer and single-instance desktop, add native previews, explicit social acceptance and an account-free guest sender.

## 112 · Wait for the real tray and compact Exit control

Previous checkpoint `83d143a`.

* Hosted Windows build 52189785414 passed, including startup, opt-out, in-place reinstall, DPAPI, automatic delivery, shortcut collision and cleanup. The browser, service, Compose and Windows desktop jobs passed. The Ubuntu scaling check timed out clicking Exit just after restoring from startup.
* Replace the startup delay with an actual D-Bus tray registration check. Wait for disappearance on Exit, activate the restored window and check that Exit has been painted before clicking. Retained all assertions including the process exit code. The revised test passed at all five scales locally.

## 113 · Native invitation routing and installed protocol

Previous checkpoint `9252ff9`.

* Added a strict two-argument protocol handler and private, bounded single-instance forwarding. The client handles a launch during initialization, restores the existing window and exchanges only a one-use code at its configured origin. Account invitations can wait through native signup or login, then require explicit confirmation. A guest panel uses the original visit without member credentials, including sending, cancellation, expiry and leaving. Added per-user protocol registration and ownership-aware removal with no automatic browser redirect.
* Passed all 73 .NET tests including two live scenarios, both build targets, web typecheck and build, 56 Vitest tests, both PowerShell parsers and the full Linux tray run. The latter exercised a real browser preparation, protocol argument forwarding to the hidden app, anonymous guest access, return to browser, live delivery, revocation and offline Stop. Documented the OS trust boundary and manual prompts.
* The Windows live driver now exercises the registered protocol with the app closed, hidden and running. It covers registration from a Friend Link, empty initial scope, explicit friend and group acceptance and a desktop guest action cancelled in the browser. Windows CI needs to confirm this new test.

## 114 · Retire desktop credentials and verify protected service paths

Previous checkpoint `ca61ad0`.

* Hosted Windows run 52190864647 passed installation, upgrade, startup, shortcut, tray, actual registered protocol launches, empty-scope native signup, consent, revocation and uninstall. All six platform jobs passed in 52190864638.
* Recovery, sign-out everywhere and restore quarantine delete native account digests and reject retired receiver IDs independently of wall time. Extended the interrupted encrypted restore drill to cover account codes, desktop accounts, shared grants, social invitations, permanent Open Links and forwarded guest access. The two-instance MySQL 8.4 restore drill passed, including log replay and retry. PHP passed 91 tests with 10,944 assertions. PHPStan found no errors.
* Checked all five Debian services and the timer. Routed status restrictions, group changes, invitation revocation and reporting through the reserved queue. The original restricted Redis ACL could redeem a handoff but could not read the resulting guest alias. Added a narrow GET selector to the deployment guide and made the real FastCGI test use both sides of that visit.
* Using the restricted SQL account and corrected Redis 7 ACL, all 73 .NET tests passed over loopback HTTPS/WSS. The concurrent pilot passed with three active receivers, nine visits and six concurrent submissions. The last stopped snapshot arrived in 100.2 ms in this sample. The live Chromium-to-X11 tray scenario passed over TLS. The FastCGI test verified availability, invitation revocation, Stop and device removal while the regular socket was detached, plus safe fallback with only the regular socket available. These synthetic results do not establish production capacity.

## 115 · Clearer account activity and real native recovery

Previous checkpoint `5478f1e` passed all six platform jobs.

* Both clients use a shared catalog for 63 English and Polish security, social and account event labels. Unknown event names have a safe fallback. The invitation owner sees sharing guidance instead of a self-join action. Device screens distinguish stopped interactions from separately suspended guest access.
* Added a native sign-up and recovery test using two devices and the private test mailbox. Verified the actual mail worker, single-use codes, invalidation of both device credentials and account sessions, fresh login without inherited permissions, and logout everywhere. It passed against local PHP. The hosted service job now runs this against its packaged backend in a dedicated test instance.
* Both Avalonia targets built without warnings. All 74 offline core tests passed, with the two live transport tests excluded from that invocation. Web typecheck, production build, 58 Vitest tests and actionlint passed. Added live browser assertions for own-link handling and readable group activity. Pending the new hosted run and the full packaged browser suite.

## 116 · Keep permanent Open Links independent of computer sign-in expiry

Previous checkpoint `23f4151` passed the six hosted platform jobs in 52251446807 and the installed Windows run 52251446723. Rebuilt its service bundle and passed all six Chromium cases over private loopback HTTPS with the restricted database and cache accounts.

* Expired device cleanup no longer deletes an unexpired or permanent Open Link. No new device inherits permission at sign-in. Web and desktop can explicitly move an unchanged scope off an expired enrollment. This checks the owner, target capabilities, desktop identity and safety revision, preserves all limits and ends previous visits. A revoked device or link cannot take this path.
* Passed 94 PHP tests with 11,333 assertions, PHPStan, OpenAPI validation, 58 Vitest tests and production web build. Both desktop targets built without warnings. All 78 core tests passed including three live cases. Fixed the test account cleanup helper to give the development proxy a fixed-length DELETE body.
* In Chromium at 390 CSS pixels, enrolled three temporary computers with empty initial scopes and explicitly allowed different types. Expired only the first test credential in an isolated database. Verified that the UI excluded the incompatible computer, required a choice, closed the old visit and reused the same URL with the original scope on a fresh visit. Removed the test account.

## 117 · Separate device readiness from authentication

Previous checkpoint `6239ac2` passed the six hosted platform jobs in 52253128265 and the Windows package run 52253128294, including installed browser delivery, tray controls and uninstall.

* A signed-in computer with no allowed types now has clear post-login guidance in both clients. The browser distinguishes connection, account and computer Stop, guest suspension, Do not disturb, expired sign-in and readiness. It asks for a destination when several computers are present and clears the draft scope when switching.
* New enrollments with colliding automatic labels receive a bounded numeric suffix under the account lock. Renaming to a duplicate fails. The client checks the returned name and still rejects unsolicited permissions, altered text and unexpected suffixes. No host name or choice of permissions enters sign-in.
* Passed 95 PHP tests with 11,418 assertions, PHPStan, OpenAPI validation, 79 .NET tests including three live cases, both desktop builds, production web build and 61 Vitest tests. Chromium and the real desktop passed the isolated tray scenario with the new readiness assertions. Both guest browser tests passed after switching the new multi-device test to use the accessible combobox name. A separate disposable desktop and Chromium walkthrough exercised automatic delivery, cancellation, revocation and cleanup. The guest, dashboard, Safety Center, editor and English and Polish previews had no horizontal overflow or axe violations in the tested viewports.

## 118 · Update the walkthrough and flow preview for automatic starts

Previous checkpoint `e69f611`.

* Replaced the old server-address and Accept-dialog instructions and screenshots with current desktop and browser captures from a disposable two-client run. Updated the service diagram, credential, withdrawal and retention guidance. The guide now follows empty-scope sign-in, explicit permission setup, link creation, an automatic guest action, cancellation, revocation and cleanup.
* The English and Polish flow previews count interactions and simulate a stop. The longest path includes delivery time. No graph, reward or execution rules changed.
* The browser build, 61 Vitest tests, the Chromium visual editor, real execution and reward branch scenario passed. The walkthrough's separate desktop and mobile run passed all six sampled axe and horizontal overflow checks. All 15 documents and 174 local links passed the documentation check.

## 119 · Stop flows with their originating browser session

Previous checkpoint `a19ae43`. Hosted checks for `e69f611` passed all six platform jobs in 52297350629 and the unsigned Windows job in 52297350618, including 78 transport/core checks, one optional private mailbox skip, installed tray delivery and removal.

* A direct action already ended on session revocation. A delayed or armed flow could still start another action. Migration 017 binds each active run to the browser session that launched it. The scheduler checks that session under the participant locks. All step deadlines are capped by session expiry. Sign-out, remote revocation, session eviction and password rotation stop corresponding steps and waiting runs. Terminal cleanup removes the temporary association.
* Applied the migration twice in both isolated development databases. Passed 98 PHP tests with 11,870 assertions, PHPStan, the production browser build and 61 Vitest tests. Added coverage for remote revocation during execution, unrelated sign-out, expiring sessions, missing sessions, delayed cancellation and password changes during task arming.
* Chromium passed the updated live flow scenario. It revokes a second browser remotely, verifies the stopped state and reason and checks there was no extra action or award. The two-instance encrypted restore and interruption drill passed with a new assertion that no flow origin survives quarantine.

## 120 · Check portable Windows build repeatability

Previous checkpoint `ecf40fa`.

* Normalized ZIP entry names, order, times and attributes. Used the same UTC timestamp on the private installer staging files, leaving caches and build inputs alone. Added a second portable build and SHA-256 comparison to the Windows workflow plus a summary linking to the unsigned review artifact and listing both inner file digests.
* Two local x64 publishes from the same revision using UTC and America/Chicago produced the same ZIP SHA-256. All 303 uncompressed entry digests matched. Verified timestamp overrides and invalid ranges, parsed the workflow with actionlint and exercised the PowerShell summary with local data.
* Repeated ZIP builds do not prove bit-identical Inno Setup executables. The updated Windows workflow still needs a hosted run.

## 121 · Keep incomplete safety settings from restarting a receiver

Previous checkpoint `46b4fd9`. All six hosted platform jobs for `ecf40fa` passed in run 52298789123.

* Require the saved sign-in choice, permissions list and all local safety fields before automatic startup. An incomplete profile now opens visibly with local pause and links off, no credentials and no permissions. A saved opt-out also suppresses restoration of a leftover encrypted value.
* Added file tests for individually missing settings. Malformed field tests now retain all other valid fields to check each validation rule independently. Passed 29 portable preference cases on Linux, with four Windows-only cases pending hosted verification. Both desktop targets built. All 79 core and live .NET cases passed with the local test service and private mailbox.
* The isolated Avalonia run passed at 100%, 125%, 150%, 175% and 200%. The extra 150% startup test damaged a disposable profile, checked the visible pause warning and Stop control and checked the saved restrictions after Exit. The first OCR check missed the text on the colored Resume button. The test now reads the explicit warning instead. Physical Windows display transitions remain on the manual checklist.
* Documentation, audio checks, contract regeneration, OpenAPI validation, actionlint, Composer validation and npm audit passed. Composer notes the intentional absence of a license.

## 122 · Verify the 0.2.0 Windows and service packages

Previous checkpoint `113a218`. No application changes in this checkpoint.

* Both jobs in [run 52300652783](https://github.com/andret2344/interaction-platform/actions/runs/52300652783) succeeded. The per-user installer SHA-256 is `26ec23f89010ebe13911b13ffb885ac295263e9051b7b1594460d5da8d984801`. Both Windows runner builds of the inner portable ZIP yielded `aed7103f4cae61d6c5302c8f24fe7ff316e19ba5f0169536638e358eeb2b8c58`. The independent Linux cross-build has its own checksum. No signing or external distribution took place.
* Installed UI, startup and opt-out, in-place reinstall, protocol dispatch, offline Stop, window restoration, storage contention, single instance, Exit and removal passed. The installed browser guest scenario passed with real delivery, withdrawal, reconnect, safety and deep links. Windows transport passed 78 cases. The optional mailbox case ran separately in the platform service job. The hosted shell did not expose the icon through UI Automation. The tests simulated the menu and hotkey callbacks. Confirm shell visibility, real keystrokes, Windows sign-in, physical display changes and the remaining Windows 10 and 11 matrix by hand.
* All six jobs in [run 52300652762](https://github.com/andret2344/interaction-platform/actions/runs/52300652762) passed. This includes 98 PHP tests with 11,870 assertions, PHPStan, Composer and npm audits, 61 Vitest cases, three protocol tests, six Chromium scenarios with private test mail, four each in Firefox and WebKit, 33 Windows integration tests, the Linux tray, offline Playground, the five-scale check and the Compose cache and gateway outage test.
* Verified the service archive from the build commit, including 1,769 entries, a second migration pass, the isolated MySQL 8.4 restore drill and restricted local HTTPS and WSS. All 79 .NET tests including private mail passed. The concurrent withdrawal run with three receivers, nine visits and six submissions observed the last stopped snapshot after 67 ms in this local sample. Live browser-to-tray delivery, reconnect, Stop, recovery and Exit passed on that stack. A separate Chromium run exercised 30 real visits, the guest admission limit, manual retry and withdrawal from an older history page.
* Validated the extracted source against 368 tracked files, initialized and preserved private settings with both Bash and PowerShell, checked Compose configuration, verified the portable ZIP's 303 entries and checked the self-contained Windows x64 GUI and runtimes. Public DNS, production email delivery, signing and deployment remain outside this review.
* The private mailbox guard rejected an extra local browser run in a shell without `APP_ENV=test`. Made this setting explicit in the packaged browser command. The service CI run above already exercised the full recovery path with the guard enabled. Updated the manual matrix for account isolation, status changes, preset snapshots, muted notifications and incomplete profile recovery.

## 123 · Name the product Yours Remotely

Previous checkpoint `4bcda60`. Both 0.2.0 workflows and all six jobs after that documentation checkpoint passed. The local six-case Chromium rerun with the private mailbox and explicit test environment also passed.

* Named the product Yours Remotely throughout the desktop, web app, PWA, account mail, API documentation, review archives, service templates and Windows installer. Renamed the .NET projects, assembly metadata, profile, tray and startup registration. Retained the original artwork, repository address, branch and historical evidence. Version 0.2.1 distinguishes these review builds from the earlier unsigned packages.
* The invitation offer, strict client validator, single-instance tests and per-user Windows registration now use `yours-remotely://invite/`. The URL still takes only the short-lived handoff code. The Windows installation identity is separate from previous development builds. Remove those manually before testing.
* Both desktop targets built without warnings. All 76 offline core tests, 29 portable settings cases and 61 web tests passed. Three live and four Windows-only cases were excluded from those local runs. All five scaled Avalonia checks (100% through 200%) passed, including the updated registration title. Added offline PWA identity, Windows product resource and private mailbox subject assertions for the next integration run.

## 124 · Align the service, browser and development tools with the new identity

Previous checkpoint `cb235ba`.

* Moved the service namespace to `YoursRemotely`. Updated session cookie and tab headers, client identification, Redis key scope, browser cache and storage keys, private test variables, build jobs, service units and example configuration together. Use the paired client and service from this checkpoint. The v1 API paths and protocol 2 receiver rules are unchanged. Existing test builds and saved development sessions are not supported.
* The PSR-4 autoload check surfaced an existing exception class declared in the benchmark script. Moved the class into its matching file. Strict autoload validation then passed, as did the benchmark with 5,000 archived links and the rollback check. Composer's lock hash changed with the root package name. Dependency versions are unchanged.
* Passed 98 PHP tests with 11,870 assertions, PHPStan, OpenAPI validation, regenerated contracts, both desktop targets, 79 .NET cases including the new mail subject checks, 61 Vitest cases, the live Chromium tray test and all three socket tests. The last of three receivers stopped in 292 ms during the concurrent local check. The desktop sign-in still created an empty receiving scope and the tray accepted only the new one-use invitation scheme.
* Verified PowerShell syntax, workflow syntax and the local Compose configuration. The packaged service, installed Windows app and browsers still need their new CI runs.

## 125 · Show Yours Remotely in the illustrated walkthrough

Previous checkpoint `f695275`.

* Recaptured the sign-in, dashboard, post-login permissions, Open Link, browser guest, message, activity and safety views and the flow editor using a running Avalonia receiver and Chromium with a synthetic account. All six browser samples passed the automated accessibility and horizontal overflow checks. The mobile Polish view remained identical.
* Replaced the previous images in the [walkthrough](WALKTHROUGH.md) and moved the 0.2.0 review evidence into its own history section. Native Windows and real mobile checks are separate from these Linux and browser captures.

## 126 · Identify project references from the .NET dependency manifest

Previous checkpoint `5eecd01`.

* The Windows packaging check rejected the renamed Core assembly while collecting third-party notices. The old project name prefix was still embedded in that step. Use the dependency manifest's project type so package and runtime notices remain mandatory even for external packages named like the product.
* Exercised the collector with the actual Windows publish manifest. It included all 21 external entries, omitted the two local projects and rejected a synthetic missing NuGet package with the product prefix. The offline Playground also passed all 13 modules, audio cancellation, emergency stop and Exit. The first service archive passed its 1,769 entry check.

## 127 · Verify Yours Remotely 0.2.1 for review

Previous checkpoint `28c7876`. Documentation only.

* Both jobs in [Windows run 52356926469](https://github.com/andret2344/interaction-platform/actions/runs/52356926469) succeeded. The unsigned installer SHA-256 is `764639f0dd1d9df072ca5785af491eccbefcb904da52658ddb20ead5bb378491`. The two Windows builds of the inner portable ZIP both yielded `76cae541852a535271832837b272bb58f9c8dab84f92827e06e547b1ac5c54cc`. The separate local cross-build produced the same digest in UTC and America/Los_Angeles. Each toolchain has its own output. Checksums help detect transfer errors. The review builds have no publisher signature.
* Validated the installed app and installer name and version, per-user setup, autostart default and opt-out, in-place reinstall, registered invitation handler, single-instance routing, per-monitor V2 context on the dashboard and preview, offline Stop, Exit and removal. The browser-to-installed-tray test covered automatic delivery, withdrawal, reconnect, Stop, recovery and revocation. Windows ran 78 .NET tests including live transport. The private mailbox case ran separately. The shell returned a tray icon rectangle, but UI Automation could not inspect the icon item. Verify actual tray gestures, hotkey, Windows sign-in, monitor changes, sleep and the other [manual acceptance cases](TESTING.md#windows-10-and-11-acceptance) on Windows 10 and 11.
* All six jobs in [platform run 52356926388](https://github.com/andret2344/interaction-platform/actions/runs/52356926388) passed. They covered 98 PHP tests with 11,870 assertions, static analysis, 61 Vitest cases, three protocol tests, six Chromium scenarios, four each in Firefox and WebKit, 33 Windows integration tests, the real Linux tray, all 13 Playground examples, five scales and recovery after losing Redis and restarting the gateway.
* Verified the 1,769-entry service archive, then ran all 17 migrations on a fresh MySQL 8.4 database with the documented roles and separate credentials. A second pass made no changes. Tested restricted Redis access, authenticated withdrawal with either FPM socket disconnected, the encrypted two-instance recovery rehearsal, HTTPS and WSS. All 79 .NET cases passed with the private mailbox, along with live tray delivery and all six browser scenarios. An additional 30-visit test checked throttling in both languages, an explicit retry and withdrawal from an older page.
* During the local HTTPS test with six parallel enrollments the regular pool reached its configured six-worker limit. Stop returned in 60.9 ms and the receiver observed it after 208 ms. With three active receivers, nine guest visits and six concurrent submissions the last stopped snapshot arrived in 99.5 ms. These are local samples only.
* Compared all 369 source files with Git, verified the extracted environment initializers with Bash and PowerShell and checked Compose. Examined 303 portable entries including both bundled runtimes and the x64 GUI executable. Checked first-party build outputs for stale names. The original repository links and historical evidence are retained. Distribution, signing, public DNS and production email delivery remain outside this review.

## 128 · Evict desktop credentials on password changes by default

Previous checkpoint `cfa6bcc`. First independent review finding.

* Added a regression that received HTTP 200 on the old native account credential before the fix. Password changes now use the same locked retirement procedure as recovery. This stops active work and revokes both desktop credentials, grants, visits, Open Links and invitation links. Browser sessions always end.
* A bilingual browser option, off by default, explains full account access and lists unexpired computers, including those offline. A list change resets the choice. The server requires exactly the reviewed set of IDs when keeping access, so enrollment during review cannot retain a new computer silently.
* Moved earlier assumptions about surviving device access into the explicit opt-out case. The recovery drill deliberately keeps a desktop before restoring so it still exercises retirement by the restore tool. The live protocol test now requires receiver disconnection and HTTP 401 on both credentials after the default change.
* Passed the four focused PHP cases (592 assertions), all three live protocol cases, all 61 Vitest tests, and the Chromium sign-in case including private test mail, a live device-list change, password rotation and revocation. Regenerated the OpenAPI contract. The full regression pass follows the remaining fixes.

## 129 · Isolate sign-in throttles by source

Previous checkpoint `254325a`. Second independent review finding.

* Browser login and native enrollment share 10 attempts per handle and source address in five minutes. Kept the 30 per IP limit and set a separate ceiling of 100 per handle. A rejected request in a lower limit cannot consume the wider handle budget. A sufficiently distributed attack or a shared IP can still delay access.
* Reproduced the 429 for the correct password on a second IP. The two new PHP tests now pass (96 assertions), including login, enrollment, case folding, untrusted forwarding headers and both wider limits. Updated the OpenAPI contract and security, API, decision and user guides.

## 130 · Preserve recovery access and bound mail delivery

Previous checkpoint `2dcab2f`. Third independent review finding.

* Reproduced replacement of a pending mail job and denial after four requests from one address. Recovery now preserves the first pending or delivered job, deadline and transport retry budget under the account lock. A lost delivery can require waiting out its original 15 minutes. Verification mail keeps the existing address ceiling and replacement behavior.
* Added independent IP, address and source-pair limits to both request and submission paths before account lookup. Kept eight attempts per pair and raised the distributed reset ceiling to 80. Recovery codes now use 20 hex characters (80 bits) to improve resistance to guessing. Updated both clients, EN and PL, and the HTTP schema. Existing 16-character verification codes are unaffected.
* All seven recovery PHP cases passed (863 assertions), including one delivery across 40 requests, expiry replacement, source isolation, absent addresses and reuse denial. The live native recovery test and the Chromium sign-in scenario both reused the first private test email after another request. Web build and 61 Vitest tests passed. No external mail was sent.

## 131 · Protect a recipient while recording abuse

Previous checkpoint `2bb04be`. Independent review finding 4a.

* The browser and native Activity views now offer a prominent, explicit link revocation or sender block beside Report only. Both languages explain that a report on its own cannot prevent another visit or request. Receipts and the shared activity event describe storage without promising a moderation response.
* The service validates the choice against the original incoming interaction, accepts no caller-supplied target and commits both actions together. Reusing the existing safety logic withdraws direct and shared grants and active work or closes every visit to the reported link. A second submission can add protection without duplicating an existing report or repeating an existing withdrawal.
* Passed 11 PHP cases (1,853 assertions), web build and type check, 61 Vitest tests, Linux and Windows cross-builds, both targeted Chromium scenarios and the native 13-module live socket scenario. The guest regression confirms HTTP 410 on re-entry. The CLI and independent retention follow in the next checkpoint.

## 132 · Keep a private operator queue independently of history

Previous checkpoint `3248aca`. Independent review finding 4b.

* Two regressions failed under the old history cascade, including immediate loss on removing a device. Migration 018 detaches the queue, backfills the reporting account and the sender account or Open Link reference and adds a handled timestamp. No content, result, visitor identifier, IP, token or free text is copied. Deleting either relevant account still erases associated reports.
* Added a CLI-only, paged list and an idempotent handle action to the service bundle. Pending records expire after 90 days from filing and handled records after 30 days from filing. Operators must review the queue and run cleanup. Saving or marking a report alone cannot promise moderation.
* Passed ten focused PHP cases (1,092 assertions), PHPStan and document checks. On a populated synthetic schema 017, interrupted migration 018 after the initial ALTER, reran twice, verified the preserved guest report after device removal and verified account erasure. No live service or external moderation was used.

## 133 · Bound clock skew independently of incoming frames

Previous checkpoint `5244f2f`. Fifth independent review finding.

* A ticket or handoff receipt now includes `serverTimeMs`. Only a measured exchange of at most one second can compensate for up to five minutes of steady offset. The local observation is bound to the connection, cannot come from a frame and is never persisted. We charge the full round trip and retain monotonic elapsed time and the largest wall-clock lead. This may end a short interaction slightly early. Divergence over one second invalidates the sample. The original five-second frame and heartbeat limits, enrollment expiry, relative ticket TTL, replay set, checked start and withdrawal vetoes remain.
* A distinct, persistent Sync system clock status and EN/PL instructions cover a mismatch. A late initial frame cannot calibrate time. The previous negative 90-second stale test now asserts the specific clock exception and empty gate together with both signs of six seconds and the inclusive five-second boundary. Tested stable measured offsets, stale and swapped evidence, rollback, suspend, slow and invalid responses, enrollment, handoffs and guest expiry.
* Passed 98 .NET tests including all live cases with private mail and both desktop cross-builds with no warnings. Five focused PHP tests (500 assertions) verified the timestamp receipts. The preceding full PHP run passed 110 cases (13,283 assertions) and PHPStan before this addition. Native Windows clock UI, suspend and TLS rejection with a badly misconfigured OS clock still need a separate VM. No machine clock was changed.

## 134 · Configure the purchased production domain without deployment

Previous checkpoint `d59d4fb`. Sixth independent review item.

* Set the production contract and Debian templates to `https://yoursremotely.app` at the apex. No server is live at that address. The local OpenAPI validator resolves an in-memory URN. Dev and test backend configurations default to loopback. Debug and unsigned review clients stay on loopback. A normal Release selects the configured HTTPS and WSS service.
* Added a network-free template check for the origin, nginx names, redirects, Host guard, certificate paths and WSS policy. Both workflows check it. Desktop CI explicitly covers all three build flavors. Native UI checks use review builds. Updated the service, security, user, Windows, decision and test guides.
* Confirmed the old address failed the new regression. Seven PHP configuration and HTTP contract cases passed (1,084 assertions), as did the Debug, ordinary Release and review Release origin tests, offline template check, workflow lint, Windows QA script parse, Compose configuration, asset and documentation checks. No request was made to the production domain. The GitHub repository is public. Following the no-publication instruction, all new commits are on the local development branch only and no hosted workflow was triggered.

## 135 · Full local regression after the six review items

Tested `4ab6c82` on Debian 13. Only loopback endpoints, synthetic accounts, private test mail and local files were used.

* Passed all 112 PHP tests (13,328 assertions), PHPStan, the rollback benchmark, cleanup dry run, Composer manifest validation (intentional license warning), npm audit and NuGet vulnerability listing including transitive dependencies. Locked .NET restore, the Linux build, Windows cross-build, Vue type check, production build and all 61 Vitest tests passed. Rebuilt icons, flow schema and OpenAPI without changes. An independent OpenAPI validation, asset, documentation, diff, Compose and workflow checks passed.
* Checked the SHA-256 and revision of the local service archive (1,772 entries). Ran migration 018 twice on each of two additional databases, including restricted migration credentials. The extracted service passed nginx, both PHP-FPM pools and fallback withdrawal, TLS certificate, Host, cookie and WSS checks. All six Chromium scenarios passed together, including private mail, reporting, Flows, Rewards and the offline PWA. The 30-visit paged history regression passed separately.
* Passed 98/98 .NET tests including live sockets and mail over local TLS. The Windows settings suite passed 29 portable tests and skipped four Windows-only cases. Xvfb passed Playground, all five scale factors (100–200% in steps of 25), the incomplete safety profile and live tray scenarios over HTTP and HTTPS. These do not verify Windows per-monitor transitions.
* All three live protocol cases passed. The TLS pilot over the extracted service passed concurrent reads, enrollments and Stop. Three receivers with nine visits and six concurrent submissions saw the last stopped snapshot after 103 ms locally. The unmodified `verifyRecovery` assertions passed with a separate disposable Redis and forced gateway process exit, including emergency Stop with Redis down (11 ms HTTP, 374 ms receiver), rejected late results, stale ticket denial and empty reconnect. The first local harness stopped the cache too early for test account cleanup. Corrected teardown order, removed the synthetic fixture and verified a full repeat. The two-instance MySQL restore rehearsal passed encrypted snapshot, truncation refusal, log replay, interruption and old-access rejection.
* Unexecuted here: native Windows installation, DPAPI, Windows tray, cross-monitor DPI and real sleep or clock correction. The full Compose image stack exceeds this workspace's Docker VFS capacity. Used native isolated services for recovery. Playwright Firefox and WebKit downloads and Composer's advisory service returned HTTP 403 even on retry. No successful result is claimed for those checks. No external email, public tests, hosted CI, signing, deployment or publication.

## 136 · Exercise real source separation and close timing gaps

Previous checkpoint `c3b9e1c`. Further verification for review items 1–3 and 5.

* A private HTTPS check bound clients to two different loopback source addresses through the extracted nginx and PHP-FPM service. Reproduced each local ceiling for an isolated test account. The second source still signed in on both clients and used the first recovery email exactly once. Confirmed one reset delivery, identical responses on an unknown address, and native credential access only on the explicit keep branch.
* Four receiver regressions failed before this follow-up. Rapid heartbeats could drop fractional elapsed time in the unmeasured path. An observed wall correction or pause could also be reversed before the next snapshot. Kept an independent monotonic deadline, retained observed time advances, rejected repeated stale timestamps against that bound and latched an expired heartbeat until disconnect. All four passed after the fix.
* Reran all 101 .NET tests including live mail and sockets, both desktop target builds, the 29 portable Windows settings tests and the live Chromium tray scenario. All passed, with four native Windows tests still skipped. A separate local fixture returned ticket timestamps ten minutes ahead and behind. Xvfb and OCR confirmed English and Polish synchronization advice after retries at 1080×732, 850×555 and 616×364, with visible Stop at both compact sizes, a registered tray icon, no socket upgrade and clean Exit. No host clock was changed. The real Windows tray text, clock correction and sleep tests remain manual.

## 137 · Repeatable clock advice checks in the desktop suite

Previous checkpoint `b3d5d91`.

* Extended the existing Xvfb scaling suite with a private loopback fixture for a ticket ten minutes ahead or behind. It generates disposable data in memory and checks the real English and Polish dashboard after a retry, Stop and advice at both compact sizes, tray registration, no WebSocket upgrade and explicit Exit. There is no host clock change or external service. The existing Linux workflow already runs this suite on the unsigned review build.
* Confirmed the test independently and again in a complete `YR_BUILD_CONFIGURATION=Release ./scripts/verify-tray --scaling` run. Release Playground passed. The ordinary Release build passed 98 core cases offline (three live cases skipped) and 29 portable Windows settings cases (four Windows-only skips). The review Release passed all 101 core cases with the private mail sink and real sockets. Both Windows Release flavors cross-built. All 73 tracked PHP files parsed cleanly.

## 138 · Verify local packages for the independent review

Build input `5372cf925f9d` on `develop/interaction-platform`. This checkpoint changes only the progress log.

* From a clean clone, built the unsigned Windows x64 portable ZIP twice with a clean between builds. Both gave SHA-256 `8b938b26fc007199f857d0c44282dac6d8dd5e12159330654c305f027457d7a3`. Checked the 303 entries, x64 Windows GUI header and bundled runtimes. Reading the packaged managed assembly offline confirmed that it selected `http://127.0.0.1:5173` and held the future production contract `https://yoursremotely.app`. No Windows application or installer ran on Linux.
* Verified the local service archive SHA-256 `7aef39231d3619b60426b38d5aa1cfc529c29f5db1ea14819642979c356767b8`, its revision, migrations and templates. Of 1,555 regular files only the revision marker differed from the archive used in checkpoint 135. Repeated all six Chromium scenarios against this extraction over loopback HTTPS and WSS. All passed. Local FPM briefly reached configured worker counts during testing. The stop checks passed, but these tests cannot establish production capacity.
* Remaining operational limits include shared-network and distributed throttling, a possible wait until code expiry after failed delivery, manual review of the private operator queue and the need for daily cleanup. See [Security](SECURITY.md), [Operations](DEPLOYMENT.md), [Testing](TESTING.md) and [Windows](WINDOWS.md). The unexecuted platform, browser, Compose and advisory checks from checkpoint 135 remain open. The previous Windows installer predates these fixes. No new installer, hosted CI run, external push, release, signing or deployment was performed. The configured production domain has no live service.

## 139 · Transfer the audit commits and repair the hosted dependency check

Previous checkpoint `37cbea6`. The owner requested transfer of the eleven review commits to `develop/interaction-platform`. A fresh clone from GitHub reproduced all eleven commits since `cfa6bcc`, the original tip and 374 tracked files. The push left `main` unchanged.

* The [initial platform run](https://github.com/andret2344/interaction-platform/actions/runs/52482439429) passed five of six jobs, including the full Compose outage scenario, Firefox, WebKit and all 33 Windows settings tests with DPAPI. The service job stopped at Composer's audit for [GHSA-76pm-m236-89rf](https://github.com/predis/predis/security/advisories/GHSA-76pm-m236-89rf) in Predis 3.8.2. The advisory covers unread replies on persistent connections. The service does not request persistent connections by default.
* Raised the Redis client minimum to 3.9 and locked 3.9.0. No other dependency changed. Kept the CI audit and its blocking behavior. The Composer update reported no advisories. The separate local `composer audit` endpoint still returned HTTP 403, so the hosted check must confirm the new lock.
* Passed all 112 PHP tests (13,328 assertions), PHPStan, Composer validation and a fresh runtime-only install with platform checks. All three live protocol cases passed. The separate local Redis outage and forced gateway restart scenario also passed, including Stop and rejection of work from the previous connection.
* In the separate [Windows run](https://github.com/andret2344/interaction-platform/actions/runs/52482439420) for `37cbea6`, the unsigned installer build, portable reproducibility check, installed UI, offline safety, tray, startup and removal steps passed. This follow-up only changes the server dependency and this record. No release, signing or deployment.

## 140 · Confirm the hosted review builds

The [platform run for `052c45a`](https://github.com/andret2344/interaction-platform/actions/runs/52483332885) passed all six jobs. This checkpoint only records the results. The eleven commits originally requested for review end at `37cbea6`, the direct parent of `052c45a`.

* Composer installed Predis 3.9.0 and reported no vulnerability advisories. PHPStan, 112 PHP tests (13,328 assertions), 61 web tests, three protocol tests and the packaged service scenarios passed. Chromium ran six browser cases, Firefox and WebKit four each. The Compose job also verified browser-to-tray delivery, withdrawal during Redis failure and recovery after a gateway interruption.
* Windows passed 33 settings tests including DPAPI. The offline desktop suite passed 98 cases and skipped the three live cases. With Compose, 100 passed and only the mailbox case was skipped. The service job passed that case separately with a private mailbox. Linux passed Playground, all five scale factors from 100% to 200% under Xvfb and both localized clock warnings.
* Downloaded the [service artifact](https://github.com/andret2344/interaction-platform/actions/runs/52483332885/artifacts/18128701962) and compared the extracted tarball with an independent build of `052c45a`. Both have SHA-256 `9af246b22fbfa32ba335fe861c53c789a6b63a545898fd6c05d17fddf2abbe6a`. Verified the embedded revision, runtime dependencies and service origin offline.
* Both [Windows packaging jobs](https://github.com/andret2344/interaction-platform/actions/runs/52482439420) passed at `37cbea6`, including reinstall, uninstall and live interactions with the installed client. The server dependency change did not alter the Windows client. The runner reported SHA-256 `f4bba1e623ceef27d5f59f3ba39d8f56383d362bb17f2c4001454e4c1ea75e8c` for the setup EXE inside the [unsigned review download](https://github.com/andret2344/interaction-platform/actions/runs/52482439420/artifacts/18127883104). It targets loopback. Actions retains these artifacts for seven days.
* Windows UI Automation could not see the notification area item. A simulated callback exercised the menu. Check icon visibility and overflow, physical tray gestures and hotkey, sign-in startup, sleep and mixed-DPI displays on [Windows 10 and 11](TESTING.md#windows-10-and-11-acceptance). No signing, release or deployment took place.

## 141 · Count one IPv6 network as one source

Previous checkpoint `8aef3cd`. An independent check of the audit fixes confirmed the password change, sign-in, recovery and report changes against a running copy. It found one gap. Source limits used the full IPv6 address, so one subscriber could rotate addresses inside a /64, exhaust the shared handle or email ceiling alone and lock the owner out again.

* `Limiter::source` now maps an IPv6 client to its /64 network before any source limit. IPv4 and IPv4-mapped clients stay individual. All limits that receive the client address use this value.
* Added a regression test. Test clients now use a separate /64 each.
* Ran all 113 PHP tests on isolated MySQL and Redis: 109 passed in the full run. Four retention and report queue tests refused to start because the database held manual test accounts, then passed in a rerun with an empty database. PHPStan reported no errors. The repeated IPv6 attack no longer blocked sign-in or recovery from another network.
* Not run for this change: web, desktop, browser and hosted checks. Distributed attempts from many networks can still reach the shared ceilings.

## 142 · Retire points and move Surprise to Flows

Fast-forwarded the development branch to `4568af0` first. The owner retired Rewards and points entirely, including the task bonus example. Migration 019 stops old work, removes incompatible drafts, removes obsolete authorizations and drops the private ledger, rewards and opt-in. The old randomized module cannot run. A new task example sends applause under an explicit reaction grant. The Surprise example flips a coin between two fully defined branches, both covered by the same grant. The web preview can trace either path without sending anything.

* Shared fields now support optional desktop positions, single or animated reactions and a glass style. The web editor shows the actual colors and emoji. Sound has a fixed playback budget. Typing defaults to completion with a ten-minute safety ceiling and an optional shorter deadline.
* Ran migration and repeat migration on isolated MySQL. Passed 111 backend tests (12,996 assertions), PHPStan, 62 web unit tests, Vue type checking and 99 .NET tests (three live tests skipped). Replaced point-specific expectations and kept security log pagination coverage with creation and withdrawal events.
* Pending at this checkpoint are native rendering, the additional three effects, Playground controls, the homepage, browser and installed-client tests.

## 143 · Three additional, independent permissions

Added separate catalog and authorization scopes for opening a single HTTPS address, showing a watermark and transforming characters in the application's dedicated practice field. No existing grant expands. Website validation never fetches a preview. Submission enforces one browser action per device per minute and a single watermark and typing modifier at a time, across all origins. The web file picker reduces local PNG/JPEG files to a strictly bounded pixel plane. No filenames or photo metadata are transferred.

* Shared invalid examples cover malformed, private and non-web destinations, oversized planes, invalid base64, extra zlib members and truncated streams. One test found .NET buffering and accepting a second stream. Keeping the last byte separate fixed it. Service delivery tests verify independent grants, simultaneous visits, clean history and termination on withdrawal.
* Passed 113 PHP tests (13,287 assertions), PHPStan, 102 .NET tests (three live tests skipped), 65 web tests and Vue type checking. Still to connect the renderer, build the local controls and run the live stack and platform checks.

## 144 · Borderless desktop effects and Playground

Moved execution, time limits, cancellation and reporting into one session per authorized interaction. A visual effect uses a borderless surface. Messages, reactions, timers and watermarks let pointer events reach the desktop. Tasks and challenges take input in their own controls. Taps move between clicks. Sound and website handoff run once without a visual host. The typing modifier runs only in the inline practice field. It cannot change other applications or inspect their input.

* Playground lists running previews and incoming work together. Stopping one preserves the rest. Stop all cancels current effects. Emergency stop additionally latches the local safety state. The dashboard and sign-in form are smaller, tone swatches show their colors and a single focus ring surrounds the whole numeric control.
* The isolated Linux Playground passed all 14 modules including a real PNG picker, a single browser handoff to a private test handler, three clips in a private audio sink, individual and grouped cancellation, offline Stop and Exit. Verified placement, color changes, moving tap targets, typing completion, no window dismissal by Escape or Alt+F4, compact layout and preservation of unfinished edits. The five simulated Avalonia scales passed, including tray restore, restart, sign-in, registration, theme changes and separately both clock notices. A stationary pointer triggered a tooltip after restart in the test. Moving it outside the restored window removed the race.
* Updated the Windows installer and live delivery checks to assert passive styling and cancellation from the main app. Windows execution and physical monitor transitions still require verification. The live browser and protocol runs are next.

## 145 · Dashboard, mobile effects and first hosted verification

* Removed the illustrated sign-in poster and the dashboard's unused summary tiles. The browser now shows people and authorized computers, shared groups, usable guest links and in-progress requests. Creating an Open Link from home opens the normal empty permission editor. Added a mobile test covering all new fields, initial empty grants, real PNG conversion and fixed one-shot controls. The receiver verifies the delivered payload.
* Local passes include 110 .NET tests with the private mailbox and live transport, all 65 web unit tests, the production PWA build and six Chromium scenarios, the live browser-to-Avalonia tray scenario and the three protocol groups. The latter stopped three active receivers under load. The local browser test for the new controls also passed alone.
* Pushed 4dfc62b. The first hosted check passed both desktop builds, offline controls and the install/reinstall/uninstall harness. The installed transport check later failed creating a shared group. The same .NET test passed through nginx and again with PHP's local server and the Vite proxy. Include the numeric HTTP status in the exception for continued diagnosis, without logging response data.
* A fresh checkout exposed a stale link to the removed incentives module. A shared JSON vector was also unavailable in the Docker and packaged site source subsets. Moved its Vitest suite beside the other cross-client unit fixture consumer outside the production source set, kept all assertions and strengthened the local link check. Updated current documentation and native acceptance steps. Use version 0.3.0 to distinguish this unsigned development iteration. Hosted recheck and refreshed screenshots pending.

## 146 · UI automation after the dashboard change

* In the hosted check for 2da45ac the service, Compose, browsers, web and Windows desktop jobs passed. The Windows package check passed 109 .NET tests with one mailbox-only test skipped. Delivery, revocation, reconnection and emergency stop passed. After reinstall the driver looked for a retired dashboard action. Assert the current **New Open Link** action together with **Resume**, **Emergency stop** and **Exit application**. Keep the subsequent veto, protected profile and account revocation checks.
* The Linux Playground test used absolute desktop positions despite different window manager offsets. Use the same window-relative input as the scaling suite and keep checking the rendered selection. Passed the full isolated Playground scenario locally after this change. Hosted confirmation pending.

## 147 · On-demand Windows draft releases

* Ordinary branch and PR checks keep the Windows build and desktop tests. A version tag or manual run triggers the installer workflow, including the same platform checks, repeat ZIP build, installation and live browser delivery. Only the draft job has write permission. It rechecks the tag, commit, file names and SHA-256 values before attaching the two unsigned packages and both checksums. Existing drafts or releases block replacement. Manual dispatch can also build without a draft.
* Passed actionlint 1.7.9 and five Linux tests that run the workflow shell steps offline against synthetic files and a substitute CLI. Covered a pushed candidate, manual targeting, malformed and mismatched tags, moved refs, duplicate releases and an altered EXE. The manual button requires the workflow on the default branch. Version-tag pushes work from this development branch. No tag or release was created, and no deployment, MSI, WinGet or signing change was made.

## 148 · Installed receiver and illustrated walkthrough

* Both Windows jobs passed for 3eb9927. Windows accepted the same protected device after reinstall, retained the local veto, refused new work after remote resume, removed revoked credentials, and handled cold and running invitation links. The portable ZIP rebuilt identically. The installer and URL handler were removed on the disposable runner. The Actions artifact is available. The integration downloaded a copy, but HTTP 403 blocked reading it back in the local shell. The published review hashes above come from the runner.
* Refreshed all eleven walkthrough screenshots and added the running list and color picker. Used a real local service, private X11 display, synthetic accounts, a real desktop enrollment and a mobile Chromium guest. Verified the message, active state and dashboard on the same visit. Captured both flow branches separately. The test deleted its accounts and the isolated database returned to zero users.

## 149 · Deadline editing and bounded desktop checks

* In the browser, entering 600 in a selected typing deadline previously hid the field by selecting the internal safety limit. Keep the optional deadline visible and clamp to 599 seconds like the native control. The checkbox alone turns off the user deadline. Passed the web build, 65 unit tests and the mobile browser journey, including this boundary and all three new effects.
* The isolated Linux job on 3eb9927 ran for over 12 minutes in a combined step that had previously taken under three. Split dependency setup, offline release tests, Playground and scaling. Bound the interactive checks and cleanup of a stuck test child so failures report the affected step. The other five platform jobs and both Windows jobs passed.

## 150 · Confirm release separation and test the packaged service

* On 3eb9927 the slow step was downloading Ubuntu packages. The next push superseded that job. The 2d7c8c7 branch push ran only the platform workflow. All six jobs passed. The previous successful Windows installer still matches the desktop sources. No tag or draft was requested for this verification.
* Hosted checks passed 113 PHP tests with 13,287 assertions, PHPStan, dependency audits, 65 web unit tests, three protocol tests, six Chromium scenarios, four each in Firefox and WebKit, 33 Windows settings and DPAPI tests, five offline release tests and the installed-toolchain checks. The desktop offline run passed 107 with three live cases skipped. Compose passed 109 with only the private mailbox case skipped. Browser-to-tray delivery, forced disconnection, cache outage and gateway recovery also passed.
* Independently extracted and verified the locally built service archive from 2d7c8c7. The digest matched the runner. Passed all 110 .NET tests including the mailbox, the Chromium-to-tray journey and the concurrency sample over private loopback HTTPS and WSS. During three simultaneous deliveries, nine visits and six competing requests, the last receiver observed Stop after 228.5 ms. This measures a local service snapshot, not an end-to-end performance guarantee.
* Passed all five simulated scales and both clock warnings, the Chromium visit history and real rate limit retry, the database benchmark with 5,000 archived interactions, and the two-instance MySQL restore rehearsal with interrupted withdrawal and a repeat check. Removed stale references to a balance from the rehearsal output and guide. Test accounts were synthetic. The native Windows 10 and 11 matrix, physical monitor transitions, real browser dispatch and signing remain outstanding.
