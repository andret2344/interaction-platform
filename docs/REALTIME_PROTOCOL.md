# Real-time envelope v1 and receiver protocol 2

Device protocol 2 is the minimum and only supported receiver version. An unsupported or absent version on a device ticket request returns 409 `update_required`. The client stops retrying and requests an update. A mismatched snapshot ends the stream. Unknown interaction types and incompatible configurations cannot start. A new protocol is required to change these semantics.

The browser, Windows receiver and local development clients use the same origin for HTTP and WebSocket. Use HTTPS and WSS off loopback. All state changes, including decisions, use [authenticated REST](API.md). The socket distributes current state and receives acknowledgments only. A request is never an instruction to start an effect.

## Session and timing

1. Obtain a 256-bit ticket with `POST /api/v1/socket/ticket`, JSON `{"protocol":2}` for devices or `{}` for members and guests, and the active session cookie or scoped bearer. A ticket expires in 15 seconds. Only the digest is stored as a Redis key. Redemption uses atomic GETDEL and rechecks the underlying credential. A guest remains bound to one visit.
2. Connect to exactly `/ws`, with no query, token, or alternate path. Browser Origin must exactly match APP_ORIGIN. A native client may omit Origin. Origin alone grants nothing. The gateway accepts at most 250 sockets, 24 pending handshakes and five sockets per credential. A new desktop socket supersedes the older generation for that device.
3. Within four seconds of opening TCP, send one UTF-8 JSON text message with exactly `v` = 1, `type` = `auth` and `ticket` = the one-use string. Never send a password, PIN, link URL, cookie or long-lived token in the socket message.
4. Expect an immediate `state` message with `seq` = 1. Each later snapshot on that socket increments the sequence by one. Validate the entire snapshot, reconcile current windows, then send `{"v":1,"type":"ack","seq":1}` with the received sequence. Every acknowledgment must be next in order. An ACK confirms receipt only. Presence starts after the first valid ACK.
5. The gateway checks for changes every 200 ms. Idle snapshots refresh about every two seconds. Active requests get additional independent checks approximately every 400 ms. Each acknowledgment renews a device's seven-second lease while the generation and prior lease remain valid. Missing ACKs for 5.5 seconds, an outstanding snapshot that old or more than 12 outstanding messages close the connection. Bad input can close earlier. A socket cannot turn an expired lease back on.
6. Desktop requires a valid state within five seconds and checks both elapsed and wall time. See [receiver time](#receiver-time) for the independent clock check. An old frame or unknown generation cannot extend an interaction. The browser has a 6.5-second watchdog and checks elapsed and wall time before accepting a frame, on wake and before a guest submission. A timeout, offline signal or invalid frame clears live status immediately, without waiting for the peer to close. A reconnect uses a new ticket, a fresh sequence and exponential backoff from 0.5 to 15 seconds plus jitter. Do not retry commands on reconnect.

Client JSON is bounded to 1,024 bytes and eight messages per second. Every object requires unique decoded names. A repeated name produces `invalid_json` and closes the socket before dispatch. The transport caps incoming packages at 4 KiB. Server messages have a 128 KiB client limit. The v1 server sends complete snapshots. Unknown versions, skipped or duplicate sequences, invalid payloads or unexpected roles require closing the stream. A client must never extrapolate a missing grant, session or action.

### Receiver time

A successful ticket response adds `serverTimeMs`, Unix milliseconds sampled by the service at issue. The native transport captures UTC and monotonic time immediately before the HTTPS POST. With a round trip up to one second and a midpoint offset within five minutes, it attaches the observation locally to that connection. A frame cannot serialize or replace it. The same rule is applied separately to a redeemed handoff and its guest panel. This is additive in device protocol 2. Clients ignoring the new field still enforce their raw wall-clock window.

* Use the service sample rounded up by one millisecond plus elapsed monotonic time **since sending**. Retain the largest observed wall-clock lead over elapsed time. Charge the full round trip, including uncertainty, against remaining time. No timestamp is persisted. A discrepancy over one second between elapsed and wall time permanently invalidates the sample.
* Reject frames more than five seconds from this bound, frames predating ticket issue and regressing sequence, generation or service time. A measured offset beyond the cap fails closed. With a missing or slow sample, apply the original five-second local UTC check without compensation. A clear time mismatch shows **Sync system clock** and retries with a fresh ticket. The independent five-second gap watchdog and acknowledged start requirements always apply.
* Even without an offset, record the latest observed time and continue counting elapsed time from that observation. Heartbeats only advance this lower bound. Repeated frames within a second cannot discard elapsed fractions. Compare both service timestamps and expiry against this bound. A detected gap stays fatal to this generation even if the local wall clock subsequently moves back.
* Enrollment and local restoration still reject an expired credential using the device's UTC. Tickets have relative lifetimes enforced by the service. Checking the OS clock is also necessary for TLS. Do not retry a consumed handoff automatically. Start a new exchange from the invitation page.

## Frame data

All WebSocket timestamps are Unix seconds. IDs except credentials and opaque revisions use 32 lowercase hexadecimal characters. Here is a synthetic member frame with a shortened revision for readability.

```json
{
  "v": 1,
  "type": "state",
  "seq": 1,
  "serverTime": 1800000000,
  "data": {
    "role": "member",
    "paused": false,
    "linksSuspended": false,
    "safetyRevision": 3,
    "revision": "opaque-change-indicator"
  }
}
```

| Role | Contents and use |
| --- | --- |
| member | Safety flags and safetyRevision, plus a 64-character opaque revision reflecting private account changes, device status and permitted friend changes. The owner’s private change signal includes active browser and guest counts so the next heartbeat catches a visit or session that expired without an explicit logout. The counts themselves stay out of socket frames. The visible member page also refreshes on return to the tab and uses a 15-second fallback read. Refresh the relevant REST resources after the revision changes. An authenticated `GET /auth/session` includes a revision taken before loading the profile. Compare it with the first frame to catch changes during setup. On a failed read, retry on the next heartbeat even when the revision has not changed. A revision confers no authority. |
| guest | sessionId, permissions, online, expiresAt, singleUse, used, remainingUses, maxRequests, maxConcurrent and up to 15 recent scoped request summaries, with active ones first. A used single-use link still lets its current visitor observe or cancel its accepted submission. The guest panel discards any outstanding HTTP read superseded by a newer read or a socket snapshot. |
| device | protocol (2), deviceId, label, generation, expiresAt, availability, paused, linksSuspended, safetyRevision, permissions, grants and requests. Labels and sender handles are data to display as plain text. None of these fields are executable. |

The desktop compares the device ID and expiry against the original enrollment on every snapshot, including after reconnect. A socket cannot extend the enrollment. Requested deadlines cannot exceed 30 seconds from creation. An accepted snapshot has at most six seconds left to start. The workflow permission on an invitation cannot change between presentation and execution.

The desktop retains up to 65,536 distinct delivery IDs for one receiver lifetime, including rejected and dismissed deliveries. Reconnects retain this set. A further distinct ID closes the stream, clears current work and displays **Restart required**. The app stops opening new streams, keeps HTTP safety synchronization available and accepts no more invitations in that receiver. See [desktop recovery](WINDOWS.md#when-the-receiver-needs-a-restart).

A grant has `id`, `source` (link or member), `sender` (owner's link label or handle), `permissions`, `allowFlows` and `expiresAt`. Link grants never authorize flows. Grants reflect the effective scope at snapshot time. Paused devices have none. Removing the last valid grant stops matching work.

A link can keep its ID while losing individual permissions. A guest receives the smaller scope in the next state. The desktop must check every active request against that state's grant, including both the resolved type and `random` for a surprise. Affected invitations disappear from the receiver's request list. The service records `link_narrowed` and erases their configurations. Unrelated requests retain their original deadlines.

The guest browser uses one validator for HTTP and socket state. A visit must retain its identity, limits and single-use setting. Its scope and lifetime cannot increase and a spent link cannot become unused. The browser checks the request list, active permissions and result shapes before applying or acknowledging the snapshot. Completed and cancelled history can refer to types that have since been removed. The browser ignores callbacks from retired sockets.

A request summary contains id, kind, randomized, status, createdAt, updatedAt, deadline, reason and result. Only the receiving device gets the active configuration, grantId, runId or null, generation, source, duration and authorizedUntil in a socket delivery. A delivery for a randomized interaction has its selected concrete kind and `randomized: true`. Both this kind and random must be allowed. The server checks all pool members and resolves to a localized catalog example before delivery. The desktop separately checks the exact bundled example, duration, eligible kind, local permission and at least two eligible choices common to the device and grant. The receiver submits an empty result for a completed surprise. The server derives `result.selected` from the resolved kind for every participant.

A terminal policy error can appear as `{"v":1,"type":"error","error":"link_revoked"}` followed by a close frame. Protocol and authorization errors generally use 1008. Binary messages close with 1003. Corrupt transport, backpressure, a crash or a network failure can close without a final message. Treat an absent stream as unavailable. Never display raw exception text or include frames in logs.

## Request lifecycle

| From | Decision or event | To |
| --- | --- | --- |
| No request | A permitted send to a live, acknowledged device | requested |
| requested | Device rejects a delivery | rejected |
| requested | Device claims a validated request, then server reauthorization | accepted |
| accepted | Device sends start and receives confirmation | executing |
| executing | Device sends a valid completion result | completed |
| Any active state | Dismiss, sender cancellation, disconnect, withdrawal, block, pause or stop | cancelled |
| Any active state | Authority or state deadline expires | expired or cancelled with reason |

Use `POST /requests/{id}/decision` with the device bearer, current generation and action. The receiver checks the grant, device permissions, local allowlist, visible text, duration, current policy version, status and immutable request contents. Only a fresh `requested` row can trigger the automatic `claim` and `start` requests. The receiver limits these to 30 attempts per minute, including across reconnects. A matching executing snapshot and start receipt are both required before rendering. Verify the echoed ID, state, deadline and gate again after each response. A Stop, dismissal or lost lease while HTTP is in flight defeats delayed success. Other clients can use the separate authorized cancel route.

A request has at most 30 seconds for delivery. After a successful claim the device has at most six seconds to start. Execution allows the catalog duration and three seconds of result transport grace. Stop local display at the duration. No window extends past authorizedUntil, device expiry, guest expiry, grant expiry or run deadline. Timeout cleanup and explicit withdrawal remove submitted content. Losing the response to a mutation leaves its result unconfirmed until reconciled by ID. Never regenerate a request ID for a transport retry. Only a new, intentional request gets a new ID.

Quiz and decision completions return a zero-based index. The server derives correctness. Click sends the exact target count. All other modules send an empty result object, including typing and points. The service derives and records the awarded amount transactionally. No entered text or keystrokes leave the typing window.

## Locking, messages and failure handling

* The API and the single gateway share the consent service. SQL account locks serialize participant changes. Each transition rechecks live authority. A single-use URL is consumed in the same transaction that inserts the first authorized request.
* A per-account SQL activity revision advances once per relevant transaction. After commit a bounded Redis set coalesces digests of affected account IDs. The worker takes at most 250 hints per check. Hints contain no commands or sensitive content, expire within four seconds and are expendable. Lost hints delay refresh until the next authoritative check. Redis failure still prevents ticket redemption and operations that require rate limiting.
* A close handler cancels work only for the departing device generation. A fresh generation retires earlier work before offering presence. A crashed worker's leases expire. Worker startup retires all previous generations. Run exactly **one** gateway for this database. Parallel independent workers would invalidate one another's connections.
* The device sees the union of account and per-device restrictions in `paused` and `linksSuspended`. A device stop remains latched after a browser resume. `availability` is one of `online`, `away`, `dnd` and `offline`. Only the first two permit delivery. Unknown modes fail closed. Local protection takes effect before the HTTP request.
* Device permission edits first remove deselected types locally. A confirmed response must name the same device. Additions require a fresh connection with the original generation and no intervening local safety action. If confirmation fails, review the current scope and make another explicit choice. Disconnect, Pause and Stop remain available during the save.
* A local emergency stop immediately invalidates windows and disallows new requests. A pending stop takes precedence over opening a new socket. It is retried with the same enrollment while available. No remote effect can be guaranteed while the network is down. Re-enrollment keeps the local veto but discards the previous account's pending commands. Use the web Safety Center to verify account-wide withdrawal if the old credential was lost.
* Resuming interactions and enabling links require the last observed safety revision. The same counter advances for permission changes, consent withdrawals and reward participation decisions. A stale command receives 409 and requires another deliberate choice. Neither action reconstructs interrupted work, earlier visits or revoked grants. The receiver verifies that a safety response advances the observed revision and contains the requested flags. If either check fails, a pending local withdrawal stays in place. The pending indicator reports the outstanding account change separately from the local veto.
* HTTP confirmation can arrive before the socket reflects a new revision. Keep Resume and Enable disabled until the displayed policy catches up. Bind a desktop gesture to the displayed action, revision and device generation. A delayed Pause or Disable cannot turn into an opt-in. Do not retry an old opt-in with a newer revision. A second opt-in waits for the first to finish. A newer pause or changed connection invalidates a late response. Local withdrawal and Exit remain available throughout.

See [security](SECURITY.md), [testing](TESTING.md) and [the v1 interaction catalog](../contracts/catalog.v1.json). For an incompatible protocol, add a new explicit version and independently test its rejection by v1 recipients before rollout.
