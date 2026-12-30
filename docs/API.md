# HTTP API v1

The [OpenAPI 3.1 document](../contracts/openapi.v1.json) describes all paths, request and response schemas, credentials, required headers and success codes. The [live protocol](REALTIME_PROTOCOL.md) covers tickets and WebSocket frames. See [SECURITY.md](SECURITY.md) for credential lifetimes, abuse limits and data retention.

## Wire rules

* Use the application origin and prefix every path below with `/api/v1`. For development the full readiness URL is `http://127.0.0.1:5173/api/v1/health`. The configured production origin is `https://yoursremotely.app` with `wss://yoursremotely.app/ws`. It is not live yet. Do not follow redirects with credentials.
* Use UTF-8 JSON. For every write including DELETE send `Content-Type: application/json`, `X-Yours-Remotely-Client: 1` and a JSON object. Send `{}` for parameterless actions. A supplied `Origin` must exactly equal `APP_ORIGIN`. Cross-origin browser access is unsupported.
* The request body limit is 65,536 bytes. Send only declared properties, with unique names, proper booleans and integers. A repeated name in one object, even if spelled with Unicode escapes, returns `400 invalid_json` before applying the action. Strings render as plain text. The server trims labels and rejects invisible-only text, control characters and unsafe text direction overrides. It validates relationships across fields and current consent after structural validation.
* Resource IDs and client-generated `requestId` values have 32 lowercase hexadecimal digits. Use cryptographically random IDs. Timestamps are Unix seconds except for the explicitly named `serverTimeMs` (Unix milliseconds). Durations and relative expiries are whole seconds. A definition `revision` is an opaque consistency value and confers no authority.
* All responses are private and non-cacheable. Do not record bodies, cookies, headers, link URLs or query strings in telemetry. No API accepts credential query parameters. Credentials are scoped to one origin and must stay out of any third-party tool.

| Credential | Obtain | Send |
| --- | --- | --- |
| Browser | `POST /auth/register` or `POST /auth/login` | Host-only HttpOnly `yr_session` cookie scoped to `/api/v1`. Also send `X-Yours-Remotely-Session` with the public `sessionId` held by this tab on protected requests. |
| Desktop | `POST /devices/register` or `POST /devices/enroll` with handle, password and an automatically generated `label` | `Authorization: Bearer <device-token>` with no ambient cookies. An owner can revoke each enrollment independently. |
| Native account | A separate `accountToken` from the same credential exchange | `Authorization: Bearer <native-account-token>` on routes marked `desktop` in OpenAPI. Use the device token for the socket and local controls. |
| Guest | `POST /guest/access` with the secret fragment value and optional PIN | `Authorization: Bearer <guest-token>` without cookies. Never send the original link secret as this bearer. |
| WebSocket | `POST /socket/ticket` using one of the above | Send the ticket in the first JSON frame at `/ws` within four seconds of connecting. Redemption is single-use. |

`POST /socket/ticket` and `POST /handoffs/redeem` return an additional `serverTimeMs` observation at issue. A native client can bound its clock from this one exchange. A ticket is still one-use with a relative `expiresIn` of 15 seconds. The observation never changes a ticket, visit, grant or device deadline. See [receiver timing](REALTIME_PROTOCOL.md#receiver-time).

Use the returned computer name. For a duplicate name at sign-in, the service adds the first free suffix from ` (2)` through ` (20)`, truncating the base to fit 60 Unicode characters. An explicit rename to another current computer’s name returns `409 device_name_taken`. Matching ignores case. Device IDs remain the authorization targets, even when a name is reused.

An Authorization header takes precedence over cookies. Never supply an empty one. `GET /auth/session` returns `{"member":null}` for an unauthenticated browser. An authenticated response includes the profile in `member` and a `revision` that can be compared with the first member socket frame. Read the profile again if it differs. A successful registration returns HTTP 201 and a session expiry. Login returns 200. Read `GET /me` to obtain the profile, session IDs, per-device permission lists and safety revision. Handle `session_changed` by dropping the old workspace and awaiting a fresh sign-in.

Native sign-up also accepts `locale` and an optional `displayName` which defaults to the normalized handle. The 201 response for either desktop operation returns separate receiver and native account tokens without a browser cookie. The native account session ends with its receiver enrollment. It can manage contacts and links, inspect account activity, remove devices and sign out browsers. It can grant or re-enable access only to its own device. It cannot change the local allowlist, issue tickets or submit receipt decisions. For this principal `sessionId` in `GET /me` is the device ID. Sign-up uses the same rate limit and password rules as browser registration. Both operations reject any `permissions` field. A new computer always has an empty list. The owner can open Permissions separately, then call `PATCH /devices/{id}` from that computer with `previousPermissions` and `permissions`. A device scope alone grants no one access.

A device calls `PATCH /availability` with `availability` set to `dnd` or `offline` to stop deliveries immediately. Switching to `online` or `away` also requires the observed `safetyRevision`. Both allow current grants. This never releases a pause, emergency stop or link suspension. The separate `stopped` and `linksBlocked` fields in an owner's device list identify the local releases still required.

## Permission presets and reports

`GET /presets` lists up to 24 templates for one account. `POST /presets` takes a label and non-empty catalog permission list. `PUT /presets/{id}` requires the current integer revision as well. A concurrent change returns 409. `DELETE /presets/{id}` removes only the template. Copy the intersection with the current device policy into a draft and show it for review. The only way to grant access is to submit the full explicit scope, target, limits and current safety revision through the appropriate grant or Open Link endpoint.

The recipient may `POST /requests/{id}/report` with `category` set to `spam`, `harassment`, `unsafe` or `other`. The optional field `protection` defaults to `none`. A report alone stops the associated guest visit, flow or individual request. This still permits fresh visits to a reusable link or further authorized requests from a member.

Use `revoke_link` for a guest to revoke the originating Open Link and stop all its visits, or `block_sender` for a member to remove the friendship, withdraw direct and shared group grants and end work in both directions. Blocking an account cannot identify anonymous visitors. The authenticated recipient never supplies a target ID. Mismatched actions, extra fields or free text return 422. Senders and unrelated accounts get 404. The first reason is saved under the participant locks. A second submission can add protection without duplicating that record. Protection and recording commit together. Success returns `{id}` for the interaction and makes no promise of moderation. The limit is 12 submissions per recipient in ten minutes. Review is [operator-only](DEPLOYMENT.md#review-abuse-reports) with no HTTP listing or handling endpoint. Reports can outlive the 30-day interaction history. See [retention](SECURITY.md#data-lifecycle).

## Optional web-to-desktop handoff

1. Use the normal HTTPS landing page first. The visitor can stay in the browser. Only on request, call `POST /invitations/handoff` with the fragment in a JSON `token` field, or `POST /guest/handoff` with an empty object and the current visit bearer. A protected Open Link requires successful PIN entry first. A 201 response contains `code` and `expiresAt`.
2. Offer a regular, user-activated link with exact syntax `yours-remotely://invite/<code>`. Only a freshly generated `h_` code plus 43 base64url characters belongs here. It lasts at most 90 seconds. Never pass a permanent fragment, account credential, PIN, arbitrary URL or command to a protocol handler.
3. The app uses its compiled origin for `POST /handoffs/redeem` with only the `code` field. Atomic consumption returns either the invitation preview with a one-use `ticket` and `validUntil`, or a guest response with `kind` equal to `guest`, a visit alias `token` and the existing `expiresAt`. Expired, missing and reused codes return 410 `handoff_expired`. Request a fresh one from the landing page.
4. A social invitation still needs explicit confirmation from a signed-in desktop. Submit only the `ticket` to `POST /handoffs/accept` with the native account bearer within ten minutes and before link expiry. A guest needs no account. The guest alias uses the same visit, permissions, history, use counters and deadline as the browser. Ending the visit on either client ends it on both. A new handoff cannot revive withdrawn access.

## Invitations and shared groups

Create a Friend Link with `POST /invitations` using `{kind: "friend", label}`. A Group Link needs kind `group` and `groupId` for a shared group you own or administer. Optional `expiresIn` is 60 to 31,536,000 seconds and `maxUses` is 1 to 1,000. Omit either value or send null to leave it unlimited. Capture the full URL once. Only its digest is stored. `GET /invitations` shows manageable entries. `DELETE /invitations/{id}` prevents future joins.

Extract the secret fragment of `/invite` before routing. Use it in the JSON body `{token}` of `POST /invitations/preview` and, on explicit confirmation with an account, `POST /invitations/accept`. No GET consumes a use. A friend invitation can complete a pending request. Acceptance never grants an interaction. Unknown, expired, used and revoked links have separate errors.

Use `POST /shared-groups` with `{label}` to start a shared group. `GET /shared-groups` returns the roster, your role, safety revision and directional device grants. Owners manage a participant via `PATCH /shared-groups/{id}` with `{memberId,action}` and one of `admin`, `member`, `remove`. Non-owners may remove themselves. Only an owner may delete the group. These are separate from private contact lists under `/groups`.

`PUT /shared-groups/{id}/permission` replaces your selection for one device using `{memberIds,deviceId,permissions,expiresIn,safetyRevision}`. Membership IDs change on rejoin. Grant IDs work with `POST /requests`. Each party can withdraw one specific relationship with `DELETE /group-permissions/{id}`. Newly joined members have no access by default.

## Email verification and recovery

Both registration endpoints accept an optional `email`. Existing members and enrolled computers can check `GET /me/email` for `verified` and `pending`, request a verification with `POST /me/email` and `{email, password}`, then use `POST /me/email/verify` with `{code}`. A replacement leaves the current recovery address in place until the new address has been verified. A verified address belongs to only one account.

Use `POST /auth/recover` with `{email}`. A valid request returns `{requested: true}` for both known and unknown addresses. Only a verified address gets a code. Submit `{email, code, newPassword}` to `POST /auth/reset` then sign in again. Recovery uses 20 hexadecimal characters. Verification uses 16. Both are case-insensitive, single-use, bound to the purpose and account, and expire 15 minutes after the job was created. An authenticated verification resend replaces its previous code. A recovery request during a live job keeps the original job, digest, expiry and delivery budget. It never requests an additional email.

Fixed 15-minute limits apply before the account lookup for known and unknown addresses alike. Recovery requests share a 12 per IP ceiling with verification mail and allow 4 per normalized email and IP pair and 40 per email. Reset submissions have separate limits of 12 per IP, 8 per email and IP pair and 80 per email. Limited attempts return 429 with `Retry-After`. A request cannot reset the guessing counters.

Members and devices may call `POST /auth/logout-all` with `{password}`. This action and successful recovery stop all active work, retire desktop credentials, revoke grants and links, and invalidate sessions, tickets and pending codes. Retired device entries remain visible until removal or routine cleanup. Only a signed-in browser changing a known password can opt out of retiring computers and sharing.

## Password and browser session management

`POST /auth/login` and `POST /devices/enroll` share fixed five-minute limits. Each source IP gets 30 attempts across handles. Each normalized handle and source pair gets 10. Only attempts admitted by both count toward the ceiling of 100 per handle across all sources. A limited response is HTTP 429 with `Retry-After` in seconds.

`PATCH /me/password` accepts `password` and a different `newPassword` of 12–128 characters for the signed-in browser member. Success returns `{"changed":true}`, clears the cookie, invalidates outstanding codes and ends all browser sessions and their work. Omit `keepDesktops` or send false to retire all receiver and desktop account credentials, stop active work and revoke the owner's grants, Open Links, visits and invitation links. Old device records can remain in history.

To keep desktops signed in and preserve sharing, explicitly send `keepDesktops: true` and `expectedDeviceIds`, a unique array of all unexpired IDs reviewed from `GET /me` (0–20, including offline computers). A kept desktop retains full native account access. The service compares the complete set under the account lock. A mismatch returns 409 `devices_changed` without changing the password or any session. Refresh the list and require another explicit choice. Never retry automatically.

Wrong current passwords return 403. Reusing the current password or submitting a short password returns 422. Password changes and account deletion share a limit of five password confirmations per account per ten minutes. Emergency controls remain independent of this limit. A new login beyond 24 active sessions ends the oldest browser session and records the action.

## From registration to a guest request

1. Register with a handle of 3–32 letters from the ASCII alphabet, digits or underscores, a display name of 1–60 characters and a password of 12–128 characters. `locale` is `en` or `pl`. Sign-in requires the exact password. `DELETE /sessions/{id}` and `POST /auth/logout` invalidate browser credentials. `DELETE /me` requires the password and erases the account.
2. Enroll the desktop. The response includes `id`, `token`, `expires`, `label` and an empty `permissions` list. Open the post-login panel and enable Message. The device sends `{"protocol":2}` to request a socket ticket and acknowledges its first snapshot before becoming available. `PATCH /devices/{id}` accepts a member's label and reduced permissions, or a device's new permissions with its exact `previousPermissions`. A permission change stops current work. A name-only change leaves work running. A withdrawn type must be granted again explicitly. `DELETE /devices/{id}` removes a device.
3. Choose a subset of the device's available interaction types. Create a link with `POST /links`. A PIN, when supplied, is a string of 4–10 decimal digits. Pass the safety revision displayed when the form opened. Creating a link consents to automatic execution of the chosen types. The following example authorizes a message on a synthetic device for one hour.

```json
{
  "deviceId": "11111111111111111111111111111111",
  "label": "Coffee break",
  "permissions": ["message"],
  "expiresIn": 3600,
  "maxUses": 1,
  "delivery": "automatic",
  "safetyRevision": 0
}
```

4. The creation response contains `link` and a one-time display of `url`. Share it through a trusted channel. Remove the fragment with history replacement before routing and exchange only the fragment value, without `#`, in `POST /guest/access` as `token`. If the response is `pin_required`, ask the visitor for the PIN and retry through the same endpoint. Keep the PIN out of the URL.
5. The visitor receives an anonymous `sessionId`, `token` and `expiresAt`. Read `GET /guest/session` and subscribe with a fresh ticket. Respect `online`, `permissions`, `used` and the session deadline. The server authorizes each request again. Reuse an existing visit on reload. A full link returns `409 guest_limit`. Each link admits 30 new visits per rolling minute and 180 per rolling hour, including visits already ended. On `429 rate_limited`, observe `Retry-After` in seconds before a manual retry. IP and PIN limits also apply.
6. Send a request using `POST /requests`. A member must include an active `grantId`. A guest must omit it. Here is a guest example with a synthetic submission ID.

```json
{
  "kind": "message",
  "config": { "text": "Coffee together?" },
  "duration": 25,
  "requestId": "22222222222222222222222222222222"
}
```

7. HTTP 201 returns a request summary in `requested` state. A single-use capability is consumed on this first authorized submission, even if later dismissed. The guest can still observe or cancel that request. A rejected submission such as an out-of-scope type cannot consume it.
8. The desktop validates authority, configuration, local policy and deadlines. It automatically submits `claim` then `start` to `POST /requests/{id}/decision` using the current generation. The app waits for both a matching response and an authorized executing snapshot. The receipt state `accepted` means the device claimed a delivery. Send `complete` with the permitted result, `cancel` on dismissal or `reject` on a local denial.
9. `POST /requests/{id}/cancel` accepts `{}` from an authorized sender, recipient, scoped guest or device. `DELETE /guest/session` ends the caller's visit. The owner can inspect `GET /links/{id}/visits`, end one visit with `DELETE /guest-sessions/{id}`, disable the link with `PATCH /links/{id}` and `{"enabled":false}` or revoke it permanently with `DELETE /links/{id}`. All terminated visits require fresh authorization. To enable one link again send `{"enabled":true,"safetyRevision":4}` with the actual revision shown by `GET /links`.

Set `expiresIn` to 60–31,536,000 seconds or omit it (or use null) for no scheduled expiration. The target must still have a current enrollment and live connection. Removing the device removes its capabilities. Set `maxUses` to 1–1,000 or null for unlimited uses. A use is one admitted interaction across all visitors. Concurrent requests serialize against this limit. Cancellation cannot refund a use. A visit can see `remainingUses`, including zero while the last interaction is still running. The owner sees `uses` and `maxUses`. If both usage fields are absent, one use is the default. The older `singleUse` boolean must agree with any explicit cap. A visit ends no later than 30 minutes after exchange. Reusable links allow 1–30 visitors, 1–20 requests per minute and 1–3 concurrent requests. For one use all limits equal one. Owners may have up to 50 current links. A guest sees at most 15 of their own requests. The server permits three outstanding interactions per recipient across all sources.

### Replacing a computer after sign-in expires

When the original computer's `expiresAt` has passed, the owner can explicitly confirm a replacement with `PATCH /links/{id}`. Send exactly `{previousDeviceId, deviceId, permissions, delivery: "automatic", safetyRevision}`. Use the link's original device ID, its unchanged permission list and the revision from `GET /links`. The new computer must belong to this account and already allow every type. A native account session can assign only its own computer. If the device, scope or revision changed, reload and ask for confirmation again.

The change ends every existing visit and associated interaction. Guests can reopen the same URL with the same PIN, remaining uses and expiry. A disabled link stays disabled. Expired, exhausted and revoked links cannot move. Removing a computer explicitly also removes its links.

### Owner access history

| Member query | No query string | `?view=current` | `?view=all` |
| --- | --- | --- | --- |
| `GET /links` | At most 200, current first | All current links, including disabled ones and used links with a live visit | Up to 25 retained links ordered by creation time and ID, newest first |
| `GET /links/{id}/visits` | At most 100, current first | Only open sessions on this link | All open sessions first, followed by up to 25 ended visits ordered by creation time and ID, newest first |

Only `view=all` adds a `next` cursor. Append `&before=` and its exact value to the same query. A null cursor marks the end. Live sessions stay at the top of **every** visit page and do not advance the cursor. A session that ends during browsing moves into the ended list at its original creation time. Return to the first page for a fresh view. Cursors grant no access and never extend retention. Removing a desktop also removes its links and visits.

### Withdraw individual link permissions

The owner may send `PATCH /links/{id}` with `{"removePermissions":["reaction"]}` for an unused single-use link or a reusable link. The list must contain distinct, exact catalog identifiers. Do not mix it with activation or a safety revision. This operation also works on disabled links and leaves them disabled. Adding access requires a new link.

The server subtracts the list from the current stored permissions while holding the owner lock. An already absent type has no effect. Any change advances the safety revision, ends dependent requests and returns the updated link. A nonempty scope preserves the URL, visits and unrelated requests. If concurrent changes leave no choices the server revokes the link and closes its visits. Revoked, expired and consumed links return 410.

## Interaction catalog and results

Use the [catalog](../contracts/catalog.v1.json) for exact field lengths, number ranges, selectable values, localized descriptions and examples. Unknown configurations are denied. A `complete` decision requires `result` even when empty. No other decision accepts that field.

| Kind | Configuration | Seconds | Completion data |
| --- | --- | --- | --- |
| `message` | text | 5–120 | `{}` |
| `overlay` | text, tone | 3–30 | `{}` |
| `sound` | approved clip | 5 fixed | `{}` after successful playback |
| `reaction` | symbol | 3–15 | `{}` |
| `typing` | phrase | 10–600 | `{}` after a local match |
| `countdown` | label | 5–600 | `{}` |
| `quiz` | question, options, answer | 10–180 | Zero-based `index`. Server adds `correct`. |
| `click` | target | 5–120 | `count` must equal target. |
| `choice` | question, options | 10–300 | Zero-based `index` |
| `task` | text | 15–1,800 | `{}` on voluntary completion |
| `focus` | label | 30–3,600 | `{}` |
| `open_tab` | url | 5 fixed | `{}` after one successful OS browser handoff |
| `image_overlay` | image, opacity | 3–60 | `{}` |
| `keyboard_mess` | scope fixed to `practice` | 5–120 | `{}` |

All visual types except `image_overlay` support an optional `position` from the nine catalog anchors. Omission requests automatic placement. Reaction `motion` is optional and defaults to `solo`. The `scatter` and `avalanche` modes cover the display and reject `position`. Click uses the anchor for the initial target. Each tap moves it. The five-second sound and browser values are internal watchdogs. Typing ends on a match with an optional 10–599 second deadline or a 600-second safety ceiling. Options are distinct and quiz answers must refer to an existing option.

* `open_tab` requires a qualified ASCII DNS hostname in an HTTPS URL (12–512 characters). No credentials, ports, IP literals, control characters, local suffixes or custom schemes. The server never fetches it. Both endpoints cap remote tab handoffs at one per receiving device per minute. A handed-off tab is under browser control.
* `image_overlay` opacity is an integer from 5 through 70 percent. Image wire format is `WIDTHxHEIGHT:BASE64`, canonical base64 of one zlib stream (at most 16,384 compressed bytes) containing exactly width × height × 4 bytes of unpremultiplied RGBA8 in row order. Each dimension is 1–1,024. Trailing members or data are invalid. No URL, filename, metadata or image file codec is needed on the receiving side.
* `keyboard_mess` changes committed text in the dedicated Playground practice field only. Input, original or transformed, never enters a payload or result. The practice modifier and watermark each allow one live request per device.

Each terminal transition removes the active configuration. `GET /activity` returns scoped summaries and audit records. Results, generated IDs and timestamps remain subject to the retention policy.

### Request timeline

Members can read older retained records in pages of 25. Each response has `entries` and `next`. Pass the exact string from `next` as `before` on the same endpoint with unchanged filters. A null value means the end. The pages are live. Return to the first page to see newly created records. Deletion or retention cleanup can shorten the list.

* `GET /activity/requests` orders requests by creation time and ID, newest first. `filter` accepts `all` (default), `incoming`, `outgoing` or `guests`. Incoming includes guests. Add `visit` with a full session ID to view one visit on your links, compatible with `all` or `guests`. Unknown and inaccessible visits each return an empty page. The ID cannot authorize a request.
* `GET /activity/security` lists the current member's own audit events, newest second first, in insertion order within each second. Its cursor counts only this member's entries at the boundary timestamp.

`GET /activity/{id}` is available to the receiving member and, for member requests, the sending member. An unrelated member gets 404. A device or guest receives 403. The response includes the same `interaction` summary seen in Activity, the requested `duration` in seconds and a `timeline` of up to four status changes. Each step has `status` and `occurredAt`. Keep the returned order even when several steps have the same timestamp.

Only the recipient sees the current `deviceLabel` and, for a still active guest visit, `visitExpiresAt`. Otherwise these fields are null. To end that visit use `DELETE /guest-sessions/{id}` with the full `interaction.guestId`. The last six characters are a display aid only. Ending a visit cancels its requests and preserves other visits on the same link. No timeline response includes request settings, text, secrets or a device generation.

## Safety and sharing

Send `{"action":"emergency_stop"}` to `POST /safety` as a member or device. This pauses incoming and outgoing work, cancels requests and runs, and suspends links and guest sessions. `pause` and `suspend_links` are also independent actions. To relax a restriction send `resume` or `enable_links` and the `safetyRevision` the person saw. A 409 requires a refresh and a fresh decision. Keep the version from the time of the decision on each grant form and link activation. Never retry with a newer version automatically. Stopped work cannot restart through this endpoint. Local desktop stop takes effect without a network response.

Use `POST /connections` with a handle and `PATCH /connections/{id}` with `accept` for the response. Acceptance permits presence visibility. Both friend and group permission writes require `"delivery":"automatic"`. A recipient uses `PUT /connections/{id}/permission` for one device, scope, expiry, the `safetyRevision` from the displayed `GET /connections` result and optional `allowFlows`. Replacing a grant retires the old ID and cancels work. Withdraw with `DELETE /permissions/{id}`. Removing a connection ends both directions. `POST /blocks` takes a handle and `DELETE /blocks/{id}` takes the blocked user's ID. A block cannot identify anonymous visitors who have a separate capability.

`GET /connections` includes the caller's contacts, grants, blocks and private groups. Use `POST /groups` or `PUT /groups/{id}` with a label and 1–5 connection IDs. A group request supplies one valid `grantId` per current friend in `grantIds` at `POST /groups/{id}/requests`. The service validates the full audience under lock and commits all or none of the invitations. Each device applies its own policy before rendering.

## Flows

* Validate a wrapped `definition` with `POST /flows/validate`. See the [schema](../contracts/flow.v1.schema.json) and [examples](../contracts/examples). One reachable trigger, 3–24 nodes, 1–12 actions, no cycles, a two-hour execution ceiling and a 32 KiB normalized definition limit apply. Conditions use a prior quiz or choice result or a server-side `coin_flip` with two equally likely branches. Both paths require permission before starting. The [Surprise example](../contracts/examples/surprise.json) specifies both effects and configurations explicitly. Graphs cannot access arbitrary data or execute scripts.
* Save a label and definition with `POST /flows`. Use `GET /flows/{id}` for editing, then `PUT /flows/{id}` with the returned `revision`. Start with `POST /flows/{id}/run` using revision, grantId and requestId. Only a friend with a live automation grant can start one. Each run uses an immutable snapshot. The first future manual task on the exact grant and generation can trigger an armed scenario within ten minutes. The run deadline includes the initiating browser session expiry. Revocation of that session cancels the run and its active interaction in the same transaction. The details report `session_revoked`. Closing a tab alone keeps the session alive.
* Both participants can inspect `GET /flow-runs`, read `GET /flow-runs/{id}` or stop with `POST /flow-runs/{id}/stop`. `armed` is the task trigger state, `waiting` indicates an outstanding request and `wakeAt` is the scheduler's next check. A receiver sees no private definition. Either participant can stop during a delay. An active definition cannot be deleted.
* To edit an account profile send `displayName` and `locale` to `PATCH /me`.

## Errors and recovery

Application failures use `{"error":"permission_denied","field":null}` or another stable code. An intermediary may return a non-JSON failure. Treat that as unconfirmed. Stop locally first when safety is at stake.

| Status | Typical meaning and client action |
| --- | --- |
| 400, 413, 415, 422 | Repair invalid JSON, size, media type, fields or scenario structure. |
| 401 | End invalid sessions. On exchange only, handle `pin_required` or `invalid_pin`. |
| 403, 404 | No authority, blocked, hidden or unavailable resource. Never infer ownership from an ID. |
| 409 | Conflict, stale revision, busy or offline device, visitor limit or duplicate request. Refresh state before any new decision. |
| 410 | Expired, revoked or consumed authority. Close obsolete controls and discard guest credentials. |
| 429 | Respect `Retry-After` when present. Rate and concurrency caps are cumulative. |
| 503 or transport error | Recover with a fresh snapshot. Never queue actions for execution on reconnect. |

Replay checks apply while the corresponding submission records exist. A timeout does not imply failure. Inspect state instead of resubmitting an interaction, claim or launch. Use the same ID only to identify the original submission. A new ID represents a fresh intentional action.

Regenerate both schemas with `node scripts/flow-schema.mjs` then `node scripts/openapi.mjs`. The server tests compare all routes and permitted principals, validate both locales of every example, and check successful request and response bodies for all operations against the generated schemas. The checks use synthetic data in memory and report schema locations without logging credentials.
