# Engineering checkpoint

Original objective: deliver a complete neutral, bilingual interaction platform, including a Windows tray receiver, browser control surface and anonymous Open Links, real service, safety controls, flows, rewards and repeatable verification. See PRODUCT.md.

Branch `develop/interaction-platform` from `a6bbb8d`. Use `git log -1 --oneline` for the latest checkpoint. Never merge directly to main.

## 01 · Design and threat model

* Completed initial repository inspection, product scope, trust boundaries, threat register and decisions. No application code existed at baseline. No sensitive component predates the threat review.
* Verified `git ls-remote origin HEAD`, `dotnet --info` (10.0.405), `php -v` (8.4.27), `composer --version` (2.11.4), Node 24, Docker 29 / Compose 2.40. MySQL 8.4 and Redis 7 images pulled. No application tests yet.
* Environment: Debian 13, two CPU cores, 8 GiB memory, limited overlay storage. Local tool environment for this Cloud machine only: `source /workspace/scratch/env`. PHP CLI and .NET installed under scratch. Rootless Docker uses VFS. Pulling a separate Debian PHP image exhausted temporary layer storage. Prefer local PHP and containers for data services in this machine.
* Unimplemented: service, clients, contracts, tests, CI and release verification. No known application defects yet. Security controls are design requirements pending implementation.
* Next: establish locked dependency sets and development/CI infrastructure. Implement account and device authentication, live authorization, tray lifecycle and the guest vertical slice, then finish the wider feature set and verification. Update this document at each milestone.
