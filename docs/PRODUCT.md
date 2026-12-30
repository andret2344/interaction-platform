# Product specification

Yours Remotely lets people share brief interactions within permissions they choose. A member can send and receive. The app never asks about relationship roles. A casual reaction, a shared focus timer and an audience quiz use the same permission model.

## Where to start

| Goal | Use | Who decides |
| --- | --- | --- |
| Try an interaction alone | Desktop **Playground**, even when offline | The person at the keyboard chooses the example and can cancel the preview. No account is needed. |
| Invite a guest or an audience | Desktop **New Open Link** or web **Open Links** | The owner chooses one named desktop, specific types, time, use and traffic limits and an optional PIN. Each visitor receives a separate session. Allowed interactions start automatically. Expiry and total uses are optional. |
| Connect two members | Desktop **People** or web **Connections** and **Interactions** | Both accept the friendship. Each grants access separately for each receiving device. A sender can keep a private group of up to five recipients. Each receiving device checks the grant locally. |
| Run a sequence | Web **Flows** | The recipient opts in to automation on one grant. The sender builds and validates a graph. Both can end a run. Every step needs current access and completes or stops. |
| See what happened or withdraw access | **Activity**, **Safety Center**, **Settings** and desktop tray | Review incoming and outgoing records, end a visit, remove permission, change your password, block a member, revoke a device or browser, pause or stop. |

## Service address

The production address is `https://yoursremotely.app`. The service is not live yet. Debug builds and unsigned review packages use a local test service. You never need to enter a server address in the app.

## Desktop home

Your computer receives a default name at sign-in. Additional computers have numbered names until you rename them in Settings. Each starts with an empty list in **Permissions**. The web dashboard shows connection and readiness separately. When creating an Open Link on the web with several computers, choose the target first. Switching computers clears the selection of interaction types.

After signing in, use **Invite a friend** or **New Open Link** for a one-time display of the URL. **People** shows invitations, friends and group members. View a person or group to grant access, check effective permissions, choose a receiving computer, send an interaction or cancel a running one. The remote editor offers the available catalog subset. Playground remains a separate local experience. **Links** lists current Open Links on this computer, visits and manageable invitations. **Activity** combines social and security events with request controls. Notification settings can mute any individual interaction type independently of access. **Settings → Devices and sessions** manages computer names, revocation and browser sign-out.

A permanent Open Link has no scheduled expiry. When a computer’s sign-in expires, guest interactions stop. Sign in, review **Permissions**, then use **Links → Use on this computer** on desktop or **Open Links → Choose computer** on the web. Confirming ends old visits and preserves the URL, PIN and limits. Removing a computer deletes its attached links.

### If the app says “Sync system clock”

Incoming interactions stop when the app cannot confirm the time. In Windows open **Settings → Time & language → Date & time**, turn on automatic time and choose **Sync now**. Check your connection. The app retries automatically. If you were opening an invitation, return to its browser page and request a new handoff. A pause or emergency stop stays in effect.

## Changing a password

If sign-in is temporarily limited, wait before trying again. Browser and desktop sign-ins share limits. Other attempts from a shared network can affect your sign-in.

Use **Settings → Change password** in the browser. All browsers sign out. By default all computers also sign out, interactions stop and you must grant access and share new links again. Leave the keep option off if someone else could have used the password. For a routine change you can review each listed computer, including those offline, and explicitly keep them signed in with full account access and existing sharing.

If you forgot your password, use the verified address on either client. Check your inbox and spam folder for a 20-character code. Requesting again within 15 minutes keeps the same code and expiry. If no email arrives, wait 15 minutes before requesting a fresh code. A successful reset signs out every computer and browser and cancels existing access and links.

## Permission presets

Create a preset in web Settings or desktop Permissions to reuse a selection with friends, the people selected in a shared group, or guests. Applying it fills the draft with the types available on this computer. Review any skipped types before saving. Changing a preset leaves existing access unchanged. Withdraw a permission on the relevant person, group or link.

To report an incoming interaction, open its details in Activity, choose **Report abuse** and select a reason. On desktop choose **Activity → Report**. Select **Report and revoke link** to permanently close that URL for all visitors, including active sessions. For a registered sender, **Report and block sender** removes the friendship and permissions between you. Blocking cannot identify someone who comes back anonymously.

**Report only** saves the first reason and stops that visit, flow or interaction. The same person can visit a reusable link again or make another authorized request. A saved report does not guarantee action by an operator. The service keeps the reason and references to the interaction, your account and the sender or Open Link for review. It copies no message content. Unhandled reports are scheduled for deletion after 90 days, handled ones after 30 days from filing.

## Availability

Choose a status in the desktop app or its tray menu. **Online** and **Away** permit the same authorized interactions. **Do not disturb** closes active work on this computer and prevents new delivery. **Offline** adds an offline presence for others. A working connection can continue receiving safety changes in either protected mode. No status releases a pause or emergency stop. Use the local **Resume** control after an emergency, then re-enable Open Links separately if wanted. Each affected computer requires its own release. Playground examples remain available without a connection.

## A first visit

1. Register on desktop or web with a handle and password. You can verify an optional email for recovery. Sign in on the receiving computer. It gets a default name and receives nothing. Later, open **Permissions** and choose the interaction types this computer may receive. Enrollment by itself shares nothing. Review the tray, Stop and Exit instructions.
2. Choose **New Open Link** on desktop or select the computer on the web. Create a short-lived Open Link and share the full URL with the intended audience. Send the PIN separately. Multiple links can coexist. Only creation reveals the full secret.
3. A browser visitor opens the URL without installing or registering. The panel shows permitted choices, current availability, limits and request status. The first authorized submission consumes a one-use link. Opening a preview or mistyping the PIN does not spend the use. If repeated visits reach a [rate limit](SECURITY.md), the visitor sees the local time to try again. A new attempt requires a click or key press.
4. The receiving app starts the authorized effect automatically. The sender can cancel while work is active. The receiver can see its source in the app, stop that effect from Playground and always reach Emergency stop from the tray. Closing the main window keeps the receiver running.
5. In **Open Links**, use **Limit access** to remove individual types permanently. Only requests that depend on the removed permissions stop. Guests keep their visits and must choose again if their draft became unavailable. The owner can also end an individual visit, disable a link, revoke it permanently or suspend all links. Ending a visit still allows a new visit through a valid reusable URL. Blocking a member does not identify an anonymous visitor.
6. Stop closes resident work immediately, even offline. The account-wide pause and suspension need service confirmation. Reconnecting never replays interrupted invitations. Resume and enabling links are separate choices. The web Stop button stays available in the mobile menu and signed-in dialogs, including while a form is waiting for the service.

See the [hands-on walkthrough](../README.md#send-the-first-invitation) and [full acceptance test](TESTING.md#live-guest-and-tray-acceptance).

## Follow a request

Select an interaction name in **Activity** or **Safety Center** to see when the interaction was sent, when the desktop received it, when it started and how it ended. You can cancel an active request from the same view. A guest request carries the same short session reference shown in the guest panel. Use **End guest session** to stop every request from that visit. For a list of visits, choose the link under **Active guests** in Safety Center. The public link can still admit new visitors until it is suspended, disabled, expired or revoked.

## Catalog

The [v1 catalog](../contracts/catalog.v1.json) defines field types, limits, duration ranges, example values, translations and result fields. All modules support local cancellation. A grant authorizes automatic starts within its limits. The receiving client verifies the current authorization and local safety state before it displays anything.

| Modules | What the recipient can do | What can leave the desktop |
| --- | --- | --- |
| Message, overlay, reaction and sound | See a click-through note or styled text. Choose a single emoji, scatter or avalanche. Sound plays one bundled clip without a popup. | Lifecycle and completion status. |
| Typing and click challenges | Type a phrase inside the app or reach a click target. | Completion, and the final count for a click challenge. Typed input stays local. |
| Countdown and focus session | Start a voluntary timed activity. Other applications remain usable. | Completion or end state. No attention tracking. |
| Quiz and decision | Choose an answer from a finite list. | The selected option index. The service computes quiz correctness and a flow can use the selection. |
| Task | Mark the task complete. | Completion can start a separately armed run on the same permission. No files or evidence are requested. |
| Open tab | Hand one HTTPS URL to the default browser. Close the tab in the browser. | Handoff status. The website can see normal browser traffic, including IP address. |
| Send overlay | Display one image as a transparent, click-through watermark on the receiving display. | Lifecycle status. The sender's device sends only a bounded resized pixel plane and opacity. |
| Keyboard mess | Type in the inline practice field while letters, numbers and accented letters change within separate sets. | Completion only. Other applications and fields remain untouched. |

See the [illustrated walkthrough](WALKTHROUGH.md) for a guest request from enrollment through revocation.

### Playground and visual effects

Pick an effect, edit it and run a preview. The running list shows the remaining time where applicable. Stop a single row or choose **Stop all** for current sessions on this computer. **Emergency stop** also pauses new work until explicit local resume. A website is outside the app once the browser accepts it.

Effects have no title bar, dragging handle, resize controls or close button. Escape and ordinary window-close commands do not dismiss them. The receiver can always stop work in the app. A position picker offers nine anchors or automatic placement. The tap target moves after each valid click. A typing challenge finishes on an exact match, with a ten-minute safety ceiling and an optional shorter deadline.

## Scenarios and boundaries

**Surprise** is a flow example. Edit the two outcomes or replace either action. The service makes one 50/50 choice at that node. The preview lets you inspect each path before running it. Neither path uses a recent draft.

Use the [example flows](../contracts/examples) to try a manual sequence, decision and task event. The editor fits the graph across or down the available canvas. Switch the reading direction in the toolbar without changing saved positions. Choose a step from the list to center it at a readable scale. **Fit to view** returns to the whole graph. **Arrange nodes** changes the layout and can be undone.

1. In **Flows** open **Quick quiz** and choose **Preview**. The first example follows the correct answer. Try another option and inspect the new branch.
2. Select **Try stopping**. The preview stops at that interaction. Undo the stop or reset the preview to compare the number of interactions and delay range. Delays exclude the time spent waiting for a task or an answer.
3. **Back to editor** returns to the unsaved draft. The service validates the draft once when you open the preview. Trial answers stay in this browser. The preview creates no visit, interaction, flow run, sound or website visit. The preview explores the graph without checking a particular recipient.
4. Save the flow when ready. A real run requires an online friend who has allowed flows and every required type, including alternate branches, for the same desktop. Anyone can dismiss their current interaction. Revoking the browser session that started a flow stops the run, including any wait for a task or delay.

Import a UTF-8 JSON definition of up to 65,536 bytes. The browser rejects malformed text and repeated object properties before validation. Only the validated definition reaches the editor.

Valid definitions are data. There is no scripting, shell access, global input capture, media URL, screen monitoring or restriction on leaving the app. Dismissal, revoked permission or lost receiver stops the affected work. See the [API guide](API.md) for graph rules.

The web interface and desktop share neutral language, light and dark themes, selectable accents, English and Polish translations and visible safety state. The PWA caches a public application shell. Network access is required for account data, delivery and changes to sharing. For private offline use, open Playground on the desktop.

The project has no billing, paid tiers or mandatory role labels. Safety remains available to everyone. [Security and retention](SECURITY.md) explains what the service stores and how deletion works. [Roadmap](ROADMAP.md) covers the evidence needed before a pilot.
