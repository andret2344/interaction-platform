# Architecture

A modular monorepo has one backend domain and two clients. The PHP HTTP entry point and long-lived WebSocket process share validation, authorization and storage. The UI never supplies an authoritative user ID.

* **backend/** uses PHP 8.4 with Symfony 7.4 LTS components and explicit SQL migrations. MySQL 8.4 InnoDB holds durable state. Redis handles bounded, ephemeral coordination. Losing ephemeral state must fail closed.
* **desktop/** targets .NET 10 LTS and Avalonia. Use an explicit application lifetime separate from the main window. Keep credential storage, notification area support, notifications and startup options at the platform edge. Separate policy and lifecycle logic from UI.
* **web/** uses Vue 3, TypeScript and Vite. Same-origin API and socket routes. Anonymous panel separate from the signed-in workspace. Cache only public, static assets for the PWA.
* **contracts/** holds versioned data-driven interaction definitions, flow schema and API contracts. Domain validators only accept enumerated modules. Never evaluate user code.

## Safety invariant

A device can receive only while its session, live connection, account, device and scoped grant all permit it. The device independently validates policy, schema, deadlines and local settings. Presentation requires a user decision. Each delivery belongs to one connection generation. A different socket cannot replay it. Stop clears resident work before any network call. No durable offline delivery queue.

Keep browser and desktop sender operations on the same HTTP handlers. WebSocket is an authenticated state channel with a short-lived first-frame ticket. Bounded snapshots allow recovery from missed updates. Recheck permissions before accepting results. Keep all safety gates independent of any future commercial entitlements.

## Change propagation

The shared composition root wires HTTP and Workerman to the same domain services. Transactions collect affected user IDs and increment durable activity revisions before commit. Redis receives short-lived digests afterward. One gateway uses those hints for faster snapshot checks. It independently refreshes idle clients around every two seconds and active requests around every 400 ms. No business content, authoritative permission or executable command travels in this queue. See [the protocol](REALTIME_PROTOCOL.md).

The web client compares the initial session revision to the socket, applies newer safety flags immediately and coalesces overlapping reads. It discards superseded results on navigation and session replacement. At most two background panel reads run at once in a tab. Profile refresh and all mutations use independent requests, so a busy activity list does not hold up Stop. Private responses are never cached by the PWA.

The browser retains only the current authenticated workspace and fetches scoped records on revision changes. The device validates the server's attestations against the local policy and monotonic lease. A local preview uses the same catalog and renderer without opening a session. The flow worker submits actions through the same bounded request service as individual senders. Ledger postings and the corresponding completion event commit together.
