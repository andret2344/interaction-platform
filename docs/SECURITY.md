# Safety, security and privacy

This service lets a person invite an action on another person's desktop. The recipient chooses whether it runs. The service and operating system are trusted. TLS protects transport in production. The service sees metadata and active payloads. There is no end-to-end encryption or independent security certification. See [the threat model](THREAT_MODEL.md) for boundaries and residual risks.

## If you need to stop

1. Use **Emergency stop** in a desktop window or the tray menu. This takes effect locally before any network call. It closes the active windows and blocks new remote interactions and links on that installation. An attached device retries the server stop when connectivity returns. If the machine is offline, other devices and senders cannot receive that stop yet. The local-only warning remains until a newer service revision confirms the requested state. Do not rely on the receiver to send an unconfirmed command after exiting, removing credentials or enrolling a different account. Use the web Safety Center on a connected device.
2. In the web **Safety Center**, stop the account, check live requests and running or armed flows, and review guest counts. An unconfirmed web stop is not proof of withdrawal at a disconnected desktop. Use the local controls too.
3. Revoke a leaked URL under **Open Links**. Ending just one visit frees the slot but permits a new visit through a reusable link. Disabling a link ends its sessions. Re-enabling it keeps the URL valid until expiry. Revocation is permanent.
4. If your password may have leaked, change it in **Settings**. Sign in again and remove unrecognized devices and browser sessions. Remove the friend's grant or block the account. Blocking ends that connection and both directions of access. It cannot identify an anonymous visitor holding a public link.
5. Resume interactions only when ready. Enabling Open Links is a separate choice after an emergency. Review live permissions first. Revoked grants, ended guest sessions, interrupted work and previous flow generations do not restart.

An account pause ends incoming and outgoing work and guest sessions. Local pause remains a veto even after someone resumes the account from another device. A normal Exit stops the receiver. Closing to tray retains the connection by design. Windows startup and saved device credentials are separate, optional choices.

## Credentials and authorization

| Boundary | Rules |
| --- | --- |
| Registration and enrollment | Unique case-insensitive handle, display name and 12–128 character password. Argon2id with 64 MiB, three passes and one lane. Enrollment requires the password even with a valid browser session. Up to 20 unexpired devices. |
| Browser | Random 256-bit opaque session. HttpOnly, SameSite Strict, host-only, path `/api/v1`, Secure on HTTPS, seven days. A login beyond 24 active sessions retires the oldest. The browser sends the displayed session ID as an additional consistency check. Same-origin JSON writes require `X-Interaction-Client: 1`. No permissive CORS. |
| Desktop | Independent 90-day bearer. Windows may save a server-bound copy via current-user DPAPI. Change the preference on enrollment or while connected. The desktop drops remembered credentials after a confirmed revocation. A new enrollment clears the previous session’s local activity. The portable Linux target retains it only in memory. Server selection permits an HTTPS origin or development HTTP on literal `localhost` and `127.0.0.1` only. Both HTTP and the WebSocket handshake forbid redirects and ambient cookies. Validate the returned enrollment scope, identifier, expiry and credential before storing it. Use only a trusted server address. |
| Open Link | The URL fragment is shown at creation. The panel removes it before routing and exchanges it via a JSON POST. A PIN is optional and hashed using Argon2id. Send it through a different channel. One-use links are consumed by the first authorized submission, including a request the recipient subsequently declines. |
| Guest | Separate anonymous bearer scoped to a single link, device and session. Up to 30 minutes or the earlier link expiry. No member cookie on guest API calls. Session storage supports tab reload when available. Leaving or revoking ends authorization. |
| WebSocket | Fifteen-second single-use Redis ticket. Authenticate in the first message. No URL authentication. Roles cannot be chosen by the client. Acknowledged, generation-bound snapshots and a watchdog detect stale receivers. See [the protocol](REALTIME_PROTOCOL.md). |
| Revocation | Account rows are locked in deterministic order for participant writes. Authority is re-read under lock. A persisted safety revision prevents stale resume commands, link activations, friend grants and reward opt-ins. Withdrawal never requires that revision. Local withdrawal immediately dismisses the invitation. Remote withdrawal propagates with network and watchdog delay. |

Every long-lived credential is stored as a SHA-256 digest on the server. Only a high-entropy secret can authenticate. Session IDs, labels and link IDs cannot. Passwords and PINs use dedicated password hashing. Keep the service, database, cache, backups, TLS private keys and OS login secure. No production key or user credential belongs in Git.

### Changing a password

The current password is required. A successful change ends **every browser session** on the account, including the browser making the change. Outstanding member tickets fail revalidation. Login, enrollment, password changes and deletion recheck that the verified password hash is still current under the account lock. An earlier password check cannot authenticate a later write after a change. Password confirmation for change or deletion is limited to five attempts per account per ten minutes.

Desktop credentials, guest visits, Open Links and permissions have separate lifetimes. Changing a password preserves these. If sharing is at risk, stop interactions and review active devices and grants as described above. There is no email reset or recovery process. Store the new password securely.

## Request boundaries and abuse controls

* Scope is the intersection of live device policy, explicit grant and optional reward participation. The desktop additionally applies a local allowlist, validates the grant, generation, text, kind, bounded configuration and deadlines, then waits for local acceptance. Re-enabling a removed type cannot expand prior grants.
* Control characters, direction overrides, invisible-only text, invalid option lists, unknown configuration fields and unsupported kinds are rejected. Content renders as text. No remote commands, HTML, external media, process control, file selection by senders, global hooks or typing telemetry. The typing challenge reports completion only. Unexpected client disconnection cancels delivery.
* Link owners set 1–30 guests, 1–20 requests per minute and 1–3 simultaneous requests per reusable link. Single use fixes each at one. Recipient caps are three concurrent requests and 30 per rolling minute. Member sending is capped at 12 outstanding and 20 per rolling minute. Groups allow one device for each of up to five recipients, three group batches per minute, with shared limits.
* Redis enforces fixed-window limits, including eight registrations per IP per ten minutes, 30 authentication attempts per IP and ten per handle per five minutes, and five PIN attempts per link and IP and 30 per link per five minutes. Untrusted proxy headers are ignored. Configure the front end to preserve the actual client address in production. Shared IPs may hit limits together. Distributed abuse needs edge controls.
* Flows are data-only directed acyclic graphs. Launch requires a separate automation grant. All paths must terminate, including both branches. A run is restricted to one device generation and at most two hours. Recheck permissions before each step. Either party can stop a run during a delay or while awaiting approval.
* No feature flag, entitlement, purchase or subscription controls withdrawal, reporting, blocking or deletion.

## Data lifecycle

Expiration and authorization checks apply at request time, independently of physical cleanup. Run `php backend/bin/prune.php --dry-run` to see aggregate counts. Run `php backend/bin/prune.php --apply` daily as the application service user. The default is a dry run. Batches of 500 and a MySQL advisory lock keep cleanup restartable. Counts cover directly matched rows. Cascades may remove additional child records. An unavailable cleanup job extends physical retention.

| Stored data | Retention and deletion |
| --- | --- |
| Profile, handle, password hash, language, safety settings, accepted contacts, groups and blocks | Until deleted by the account owner, relationship change or account deletion. Unaccepted invitations are cleaned after 30 days. No email, real name, relationship role or date of birth is required. |
| Session and permission digests or identifiers | Browser sessions and friend permissions are removed on revocation or after expiry by cleanup. Device records are deleted on removal or cleaned 30 days after expiry, cascading to attached links, requests and runs. |
| URLs, visits and PINs | SQL retains a token digest, never the full URL. Cleanup drops PIN hashes of used, expired or revoked links. Link and visit rows remain for history for up to 30 days after expiry or revocation, subject to earlier parent deletion. |
| Interactions | In-flight content is cleared on terminal transition. The service retains kind, IDs, timings, status, reason and structured results such as option index, correct answer flag, count or amount. Terminal records are cleaned after 30 days with their transition history. No recording of screen, audio, keystrokes or files. |
| Flows | An author's saved definition includes action content until the author deletes it. A run has a snapshot while active. Terminal runs discard steps and the last result, retaining the title and event metadata for up to 30 days. Deleting a saved flow also deletes its run history. The recipient sees the sender and status, without private definition contents. |
| Rewards | Definitions last until deleted. Private ledger entries persist until account deletion, including accepted reward labels and amounts. Opting out stops new credits and withdraws point permissions. An accepted entry belongs to the recipient and can remain after a sender deletes their account. Avoid personal details in labels. |
| Audit and Redis | Audit events use IDs, times, action names and limited context for up to 90 days. The UI shows recent records. Redis stores short-lived ticket data and quota counters keyed by digests. IP-derived keys are pseudonymous and can be guessable. Avoid exporting them. |
| Local state | Browser preferences survive sign-out. Guest reload tokens are tab scoped. The service worker stores only an explicit public shell and static assets. Desktop preferences live under the current user's local application data. Local playback and preview history stay in memory. Exported JSON, clipboard history, downloads and browser extensions remain under the user's control. |

**Account deletion** requires the password. It stops associated work and deletes the account, session and device records, link and visit rows, grants, group membership, authored flows, related interactions, personal ledger and audit rows through SQL cascades. Other members' own independent ledgers and audit entries may remain. Deletion does not contact offline machines, erase a friend's exported file, or instantly purge backup media. Remove local saved credentials and browser data separately on shared computers.

## Operator checklist

Use the [deployment guide](DEPLOYMENT.md). Disable request logging for capability paths, redact authorization and cookies at every proxy, and disable debug toolbars, request body tracing, analytic scripts and production exception argument capture. Application failure logs omit exception messages, request parameters and SQL. General-purpose dev servers can log paths, so never put credentials in the query string or use a public development server. Test output should never include credentials. Browser tests use synthetic users, a location-only reporter, no screenshots, video or traces, and no retained failure artifacts.

Keep encrypted, access-controlled backups with a documented expiration window. During restore, keep the service unavailable until previously deleted accounts and revocations are reconciled. Invalidate old sessions, device credentials and links before reopening if revocation history is uncertain. Rotate database and cache secrets after compromise. Use trusted TLS, exact origin routing, private MySQL and Redis and separate migration privileges. Monitor aggregate failures and resource pressure without message content.

Review lockfiles and run the dependency checks in [TESTING.md](TESTING.md). Require a fresh independent security review and load test before public hosting. If reporting a suspected issue, send a minimal synthetic reproduction privately to the repository owner. Do not post real URLs, credentials, devices or personal interaction history.
