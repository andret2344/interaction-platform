# Architecture

One PHP domain serves two clients. The HTTP kernel, account mail worker and a single WebSocket worker share [domain services](../backend/src/Services.php), MySQL, Redis and the same catalog. Client state is a view of current access. The service commits changes after checking authorization. A scoped grant or active Open Link gives consent. The receiver independently enforces the current scope and local safety state.

## Processes and trust boundaries

```mermaid
flowchart TB
    M["Member workspace · Vue"] -->|HTTPS| N["Same-origin nginx"]
    G["Guest panel · Vue"] -->|HTTPS| N
    D["Desktop · Avalonia"] -->|HTTPS| N
    M <-->|WSS| N
    G <-->|WSS| N
    D <-->|WSS| N
    D --- P["Local policy · consent · Playground"]
    P --- T["Tray · notification · audio adapters"]
    subgraph private["Private service network"]
      H["Symfony HTTP kernel"]
      W["Workerman gateway and flow scheduler"]
      S["Shared application services"]
      Q[("MySQL 8.4")]
      R[("Redis 7")]
      H --> S
      W --> S
      A["Account mail worker"] --> S
      S --> Q
      S --> R
    end
    N -->|"/api/v1"| H
    N <-->|"/ws"| W
```

* **Browser.** Vue 3 and TypeScript run on the application origin. The [entry point](../web/src/main.ts) chooses a member router or an isolated guest application. The guest exchanges a scrubbed URL fragment and optional PIN for a scoped bearer. Its API requests omit member cookies. The installable PWA caches only public static files. Offline user data and deferred changes are unsupported.
* **Desktop.** [.NET 10 core](../desktop/YoursRemotely.Core) implements the protocol, independent catalog validation, liveness, local vetoes and the receiver state machine. The [application host](../desktop/YoursRemotely.Desktop/AppHost.cs) owns the explicit process lifetime and approved windows. Closing the dashboard can hide it without stopping the receiver. Platform-specific storage, tray, startup, notification, single-instance and approved audio operations stay under [Platform](../desktop/YoursRemotely.Desktop/Platform). The local Playground uses the same catalog and execution windows without requiring a session.
* **Service.** PHP 8.4 uses Symfony 7.4 LTS components. [HTTP](../backend/src/Http/Api.php) handles versioned reads and all writes. The [gateway](../backend/src/Realtime/Gateway.php) distributes bounded, authenticated snapshots, checks acknowledgments, expires work and advances bounded flows. Neither socket frames nor user data contain executable code.
* **Abuse reporting.** Recipient reports can atomically revoke the source link or block the member through existing lifecycle logic. The content-free review queue survives routine interaction cleanup. Operators use the [local command](DEPLOYMENT.md#review-abuse-reports). A handled marker does not itself block anyone.
* **Hosting.** Development Compose runs a loopback web entry point, a PHP development server, a migration job, mail worker, gateway and private data services. Conventional Debian uses nginx, private PHP-FPM, systemd and a retention timer. [Deployment](DEPLOYMENT.md) explains the differences. Production requires TLS. The trusted service can read active content. There is no end-to-end encryption claim.

## From invitation to completion

The [single production origin](../contracts/service-origin.txt) is `https://yoursremotely.app`. It is configured for a future service. There is no live deployment. Both native and web accounts use the same service. A fresh desktop sign-in returns an empty interaction scope. Only the authenticated receiver can add capabilities through the separate Permissions panel. A recipient separately grants a sender or a link the right to start a subset of those interactions.

```mermaid
sequenceDiagram
    participant Guest
    participant API as HTTP domain
    participant Worker as Gateway
    participant Desktop
    participant Owner as Recipient
    Desktop->>API: Exchange device credential for a one-time ticket
    Desktop->>Worker: Authenticate new generation
    Worker-->>Desktop: Send initial policy snapshot
    Desktop->>Worker: Acknowledge and become available
    Guest->>API: Exchange link and optional PIN
    Guest->>API: Request a permitted action with a unique ID
    API->>API: Lock, validate, check live scope and record request
    API-->>Guest: Requested
    Worker-->>Desktop: Current policy and delivery
    Desktop->>Desktop: Validate grant, local allowlist, payload and deadline
    alt Grant missing or local safety active
        Desktop->>API: Cancel without rendering
    else Independently authorized
        Desktop->>API: Claim and then request start
        API->>API: Recheck state and permission for both writes
        API-->>Desktop: Executing with deadline
        Worker-->>Desktop: Matching executing snapshot
        Desktop->>Owner: Run the scoped effect and expose local stop controls
        Desktop->>API: Send permitted result fields only
        API->>API: Validate result and scrub live configuration
    end
    Worker-->>Guest: Updated scoped state
```

The same path handles individual requests, grants to members of shared groups, private group submissions and flow actions. A group locks all affected accounts and submits atomically. Each receiver then validates independently. A flow needs the separate automation permission on its exact grant. The scheduler checks the originating session, grant and receiver before advancing. Logging out closes the active step as well as a delayed or armed run. Losing authorization, a deadline or a live device ends work. There is no offline queue.

## Effect execution

Each local preview and authorized delivery owns an [InteractionSession](../desktop/YoursRemotely.Desktop/Views/InteractionSession.cs). The client checks the live grant and generation before starting and while running, even if the main window is in the tray. Its deadline is the earlier of a local monotonic budget and the service deadline. Cancellation closes the visual surface, ends audio or clears the local typing modifier. The controller handles completion and withdrawal independently of presentation. An irreversible OS handoff runs at most once.

[Playground](../desktop/YoursRemotely.Desktop/Views/Playground.cs) shares the editor with native sending. Its running list subscribes to session changes without recreating drafts. Up to six previews can coexist. Only one sound, watermark and practice modifier can run per kind across local and remote sessions. Stop all cancels this device's running effects. Emergency stop additionally blocks new sessions, persists locally and synchronizes withdrawal with the service.

Passive surfaces use the display containing the receiver's main window, device-independent sizing and local position calculations. On Windows only the app's own visible effect window gets transparent, non-activating tool-window flags. On X11 the app sets an empty input shape for that surface. Cancel a passive effect if input transparency cannot be established. Full-screen surfaces also require compositing. No sender knows display geometry.

## Data ownership and consistency

| Module | Durable state and responsibility |
| --- | --- |
| [Security](../backend/src/Security) | Users, browser sessions, device-bound native accounts, receiver credentials, email verification, password recovery, safety revisions and scoped authentication. SQL holds digests for bearer secrets. |
| [Sharing](../backend/src/Sharing) | Open Links, visits, social invitations, one-time handoffs, friendships, blocks, permission presets, directional grants, shared groups and private address lists. A visit belongs to one link. A member grant belongs to one sender, one owner and one device. |
| [Delivery](../backend/src/Delivery) | Typed validation, effective scope, requests, transitions and participant history. Every request binds one authorization and device generation. Terminal transitions scrub configuration. |
| [Flows](../backend/src/Flows) | Versioned definitions, automation permission, launch IDs, active graph copies and event history. Editing a definition cannot modify a running copy. |
| [Realtime](../backend/src/Realtime) | Leases and generation checks, per-role snapshots and post-commit wakeups. Redis also provides expiring rate counters and one-time tickets. |

[SQL migrations](../backend/migrations) use InnoDB. Modifying multiple participants acquires account locks in stable order. Reload authority inside the transaction. Stale safety relaxations fail on a changed revision. Withdrawal never needs a matching revision. Client-generated submission IDs protect against replay. Use [the API guide](API.md) for wire formats and [retention rules](SECURITY.md) for pruning and deletion.

Transactions increment durable activity revisions before commit. Redis receives short-lived digests of affected account IDs afterward. Wakeups are hints. One gateway refreshes idle clients around every two seconds and checks active work around every 400 ms even when notices are missed. An unavailable ticket or required rate counter prevents admission. A new gateway cannot resurrect work bound to an old connection. See [the real-time protocol](REALTIME_PROTOCOL.md).

The web client compares the initial session revision to the socket, applies newer safety flags immediately and coalesces overlapping reads. It discards superseded results on navigation and session replacement. At most two background panel reads run at once in a tab. Profile refresh and all mutations use independent requests. Desktop Stop clears resident work before any network call. An offline veto remains local while the device is waiting for service confirmation.

## Adding an interaction

1. Define the identifier, bilingual labels, bounded fields, duration, example values and output schema in the [catalog](../contracts/catalog.v1.json). Choose a separately grantable permission. Keep the module out of old grants. Preserve old clients' fail-closed behavior.
2. Use the existing field validators or add a new explicit field type in both clients and the service. Define cross-field checks, server-computed outputs and any compatibility boundary. Do not send typed phrases, executable expressions or file and media URLs.
3. Add a cancellable execution path to [InteractionSession](../desktop/YoursRemotely.Desktop/Views/InteractionSession.cs). Add a visual host to [InteractionWindow](../desktop/YoursRemotely.Desktop/Views/InteractionWindow.cs) only when needed. Update both composers, activity, Stop and accessibility tests.
4. Regenerate the flow and OpenAPI contracts. Add successful and invalid payloads, wrong-grant, result forgery, old-generation and playback/cancellation checks using [the test guide](TESTING.md). Use a new protocol version for incompatible changes.

See [decisions](DECISIONS.md) and [threat model](THREAT_MODEL.md) for trade-offs and residual risks. Future optional features must stay outside the authorization, local safety and account-deletion paths.
