# Engineering checkpoint

Original objective: deliver a complete neutral, bilingual interaction platform, including a Windows tray receiver, browser control surface and anonymous Open Links, real service, safety controls, flows, rewards and repeatable verification. See PRODUCT.md.

Branch `develop/interaction-platform` from `a6bbb8d`. Use `git log -1 --oneline` for the latest checkpoint. Never merge directly to main.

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
