# Roadmap

The review branch contains the first end-to-end implementation. [Engineering checkpoints](PROGRESS.md) record which builds and tests actually ran. [Testing](TESTING.md) separates reproducible automation from Windows checks that require a person at the machine. There is no scheduled release date.

## Before a private pilot

| Priority | Work | Evidence needed to proceed |
| --- | --- | --- |
| 1 | Repeat the [live tray scenario](TESTING.md#live-guest-and-tray-acceptance) on Windows 10 and 11. Exercise a second monitor, different DPI, taskbar restart and notification suppression. | Record the package digest and results in the [Windows matrix](TESTING.md#windows-10-and-11-acceptance). Resolve failures involving consent, missing controls, visibility, stale execution or incomplete shutdown first. |
| 2 | Test accessibility with keyboard-only navigation, Narrator and native scaling, plus mobile Safari and Android Chrome. Have a Polish speaker review both language variants in context. | A guest and an owner can independently understand and withdraw access. No clipped safety controls. Screen readers announce incoming requests and their source. |
| 3 | Have an independent reviewer assess endpoint authorization, link leakage, policy races, session termination and exposure of stored data. Take a fresh dependency inventory. | Findings, mitigations and repeatable regression tests. No unresolved bypass of consent, revocation or account isolation. |
| 4 | Choose a small pilot load and rehearse it with synthetic traffic and disposable databases on representative hardware. Include paused receivers, caller bursts, clock changes, cache loss and worker restart. | Report latency percentiles, open connections, memory, queue age and observed cutoff times. Preserve quotas, watchdogs and generation checks. Stop admission before load could compromise timely withdrawal. |
| 5 | Rehearse [Debian deployment](DEPLOYMENT.md), encrypted backup, restore, deletion and rollback on an owner-approved host. | One gateway, verified TLS and same-origin WebSocket upgrade, isolated data services, active retention timer, no credentials or message contents in logs, successful restoration and a working guest-to-tray check. |
| 6 | Review provisional branding, third-party notices, privacy and distribution terms. Arrange signing through an owner-approved identity. | Authoritative license and terms, verified signed Windows builds and installer, trusted checksums and a support contact. |

## Next product iterations

* **Recovery and device trust.** Evaluate passkeys and a recovery process that works without collecting relationship or contact information by default. A recovery action must invalidate existing browser credentials and provide a clear way to retire lost devices.
* **Public sharing.** Evaluate optional guest waiting rooms and temporary per-link admission windows on the evidence from a pilot. Keep private personal use simple. Preserve independent request quotas, PIN protection and immediate owner controls.
* **Flow usability.** Test the [interactive preview](PRODUCT.md#scenarios-and-boundaries) with first-time authors. Check comprehension of alternate branches, random delays, recipient approvals and the difference between projected and actual ledger entries.
* **Capacity.** A second gateway would require exclusive generation ownership, reliable wakeup routing across workers, one scheduler lease and partition tests. Until those hold, operate one gateway. Measure the existing service first.
* **Desktop targets.** Validate more Linux shells and audio backends before making support claims. A macOS port needs its own status-item, credential, notification, signing and lifecycle checks.

These are future options. The current version has no payment processing, subscription checks, public directory or remote administration. If optional customization or larger groups are introduced, keep account deletion, blocking, audit access, revocation, pause, Stop, exit and basic interactions available to everyone. No feature flag may expand an existing permission.
