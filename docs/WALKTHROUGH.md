# Yours Remotely from first sign-in to a guest message

Harper wants to receive a short note from someone with a browser. These captures use the running desktop on an isolated Linux display and the web app in Chromium. The account and message are synthetic. The test removes the synthetic accounts and their links afterwards.

## Sign in on the receiving computer

Use **Create an account** in either app. To sign in on desktop, enter your handle and password. You can verify an email for password recovery. The computer gets a name automatically. You can change it later in Settings.

![Desktop welcome page with handle and password, password recovery, account creation and offline Playground.](screens/onboarding.png)

**Try Playground offline** opens local examples before sign-in. These previews need no account and create no grants. Select a color or emoji and optionally a position. Start several effects, stop one from the running list or choose **Stop all**. Emergency stop also pauses future work.

![Two previews running at once, with separate Stop controls and the four selectable overlay colors.](screens/playground.png)

After sign-in the dashboard shows the connection, current availability and shortcuts to invite people or create an Open Link. This example already has a friend and a group. Neither can send anything yet.

![Home after sign-in with a connected computer and no incoming permissions.](screens/desktop.png)

## Choose what this computer can receive

Open **Permissions** after signing in, or press Ctrl+P. The new computer starts with every type unchecked. Harper selects **Message** and **Reaction** and chooses **Save permissions**. This list limits what anyone can send to the computer. It gives nobody access on its own.

![The post-login Permissions panel with the local list and separate controls for people, links and presets.](screens/permissions.png)

For people with accounts, **Invite a friend** creates a Friend Link. In **People**, a group owner or administrator can also share a Group Link. The recipient can register and then confirm the invitation. Sending interactions requires a separate grant. For a group, select the members who should receive permission. Later arrivals do not inherit it.

## Share a guest link

Choose **New Open Link** on the receiving desktop, or **Open Links → Create link** on the web. If several computers are registered, select the intended target. For a first test, keep the one-hour, one-use defaults and allow only **Message**. Creating a link lets its visitors start the selected actions automatically.

![Desktop Open Link form with the default limits, optional PIN and the two types previously enabled on this computer.](screens/open-link.png)

For this example Harper names the link *Coffee break*, allows both types and clears the use limit. **Never** removes scheduled expiry. Either choice still limits each guest visit to at most 30 minutes and each interaction to its own deadline. Copy the full URL while it is visible. Send any PIN separately.

Close the desktop window with **X**. With the default settings and an available tray, the app keeps running. The icon, pause and emergency controls remain available with interaction notifications muted.

## Send from a browser

Open the URL in a private browser window. No account, pairing or installation is required. The optional **Use desktop app** suggestion can be dismissed. If the browser cannot find an installed handler, stay on the page and continue.

Choose **Message**, type a note, set the duration and use **Send request**. The session reference helps Harper find this visit. It cannot authorize requests.

<img src="screens/guest.png" width="342" alt="The guest selected Message, wrote Coffee together? and chose a 90-second limit.">

The receiver checks the grant, live connection and limits. A message appears as text on a translucent background and disappears at the end of its duration. Clicks reach the underlying desktop. Open Playground to see the source and time left, or to stop one effect. **Emergency stop** in the main app or tray also blocks new work.

![A guest message displayed as a translucent text overlay without dialog controls.](screens/message.png)

![Web dashboard showing the same visit and an interaction in progress.](screens/home.png)

## End access

* **Cancel request** ends one interaction. **End guest session** stops all work from one visit. A reusable link can still admit a fresh visitor.
* Under **Open Links**, limit the allowed types, disable the link temporarily or revoke it permanently. If a link was shared too widely, revoke it.
* Under **Activity**, open an incoming interaction to report abuse. Use **Report and revoke link** to stop new visits as well. **Report only** leaves the URL usable. **Report and block sender** closes account access between you. Anyone who knows another public URL can still visit anonymously.
* **Emergency stop** works locally even offline. The service must receive the stop before it can apply across the account. After reconnecting, resume explicitly on each stopped computer. Enable Open Links separately if desired. Old interactions stay cancelled.

<details>
<summary>Safety Center during the guest visit</summary>

![Safety Center with the stop control, active request, guest visit, sessions and user blocking.](screens/safety.png)

</details>

## Try a branching flow privately

In **Flows**, choose **Quick quiz**. The example runs a quiz and then a Reaction or a Message according to the answer. Select a step to edit it. Use the controls below the canvas to zoom, fit, change direction or arrange the graph.

![Six connected steps with separate Yes and No branches in the visual flow editor.](screens/editor.png)

Choose **Preview**. Mercury follows the correct branch. Picking Venus changes the possible outcome to a message. **Try stopping** shows where execution would end. The service validates the draft and the browser simulates it without sending anything.

![English preview with Mercury selected, a star reaction and the required permission list.](screens/flow.png)

<details>
<summary>Alternate branch on a phone in Polish dark mode</summary>

<img src="screens/pl.png" width="342" alt="Polish preview with Wenus selected and the alternate branch highlighted.">

</details>

See [product behavior](PRODUCT.md), the [test matrix](TESTING.md) and [security guidance](SECURITY.md) for limits and recovery steps.
