# Follow a guest invitation

Sam wants to invite a friend to a coffee break. The friend has a phone, a browser and an Open Link. Sam chooses a desktop, allows two kinds of request and decides whether to accept the message when it arrives.

These captures show the running web app in Chromium and the Avalonia receiver on an isolated Linux display. They came from one local session with a synthetic account. The link was revoked and the account was deleted. To follow along, [start the development service](../README.md#start-the-local-service) and use a private browser window on the same computer for the guest.

## Choose a desktop

Register in the browser, then enter the same server address and account details in the receiver. Both boxes start clear. Sam selects **Messages** and **Reactions**. Connecting the desktop does not give anyone permission to send a request.

![The receiver explains local consent, close-to-tray behavior and how to exit. No permissions are selected.](screens/onboarding.png)

For a private test, choose **Try Playground offline**. It works before sign-in. Use **Dismiss** or Escape to cancel.

## Share a limited invitation

In the browser, open **Open Links** and select **Create link**. Sam labels the link *Coffee break*, chooses the connected desktop and enables Message and Reaction. This example uses a one-hour reusable link with up to three visits at once, two concurrent requests and five requests per minute. Each guest session lasts at most 30 minutes and ends earlier if the link expires or is revoked.

Copy the URL before closing the creation dialog. Anyone with a valid URL can try to use it. If you set a PIN, send it separately. Close the receiver's main window with **X**. With a working tray and the default settings, the receiver stays connected.

The guest opens the URL and chooses **Message**. The session reference helps Sam identify a visit. It cannot authorize requests.

<img src="screens/guest.png" width="342" alt="The phone offers Message and Reaction. The guest has typed Coffee together? and selected 90 seconds.">

## Decide when a request arrives

The receiver first shows the source, type and maximum duration. Sam can decline without seeing the note. The time in the upper right is the remaining decision window. Accepting causes another service authorization check.

| Before Sam accepts | After approval |
| --- | --- |
| ![Invitation from a guest via Coffee break with Accept, Decline, Dismiss and Emergency stop controls.](screens/invite.png) | ![Message reading Coffee together? with Done, Dismiss and Emergency stop controls.](screens/message.png) |

Sam can use **Done** to finish or **Dismiss** to cancel. The web dashboard identifies the active link and direction of the request. The private message text stays out of the activity entry.

![The dashboard shows one connected desktop, one active link and an incoming message in progress.](screens/home.png)

In **Activity**, select **From guests**. Choose a request name to see when it was sent, accepted and started. **Older** and **Newer** move between pages. **Security log** lists sign-ins, changes to access and guest visits. Neither view contains the message text.

To check a single visit, open the guest count on *Coffee break* and select the request count beside the session reference. **All visits** takes you back. **End session** stops requests from that visit. A reusable link still permits another visit.

## End access

For this example, Sam goes to **Open Links**, chooses **Revoke** for *Coffee break* and confirms. The desktop closes the message and the visitor sees **Session closed**. Reopening the URL cannot create another visit. Double-click the tray icon to restore the receiver, then choose **Exit application** to quit.

For a wider stop, use **Emergency stop** in the desktop app or tray. It closes the local windows even without a connection. Confirm the account-wide pause and suspended links from a connected browser. Resume interactions and re-enable valid Open Links separately when ready. Cancelled work stays cancelled.

<details>
<summary>See the Safety Center during the invitation</summary>

![The Safety Center shows the stop control, permission switches, active requests and runs, sessions and guests.](screens/safety.png)

</details>

## Try a branching flow without sending an invitation

In **Flows**, choose **Quick quiz**. The quiz continues to a Reaction or a Message based on the answer. Select a step to edit it. Use the controls at the bottom of the canvas to zoom, fit, change direction or arrange the steps. You can also use the step and destination lists without dragging.

![Six connected steps with separate Yes and No branches in the visual flow editor.](screens/editor.png)

Choose **Preview**. Mercury follows the correct branch. Picking Venus changes the possible outcome to a message. **Try a decline** shows where execution would stop. The preview validates the draft and keeps the simulated answers local.

![English preview of the quiz with Mercury selected, a star reaction and the required permission list.](screens/flow.png)

<details>
<summary>See the alternate branch on a phone in Polish dark mode</summary>

<img src="screens/pl.png" width="342" alt="Polish preview with Wenus selected. The No branch shows a Message step followed by the end of the flow.">

</details>

Running a saved flow requires a friend who enabled automation and every required type on one desktop. An Open Link cannot launch a flow. See [flow limits and permissions](PRODUCT.md#scenarios-and-boundaries), the [live tray test](TESTING.md#live-guest-and-tray-acceptance) and the [Windows checklist](TESTING.md#windows-10-and-11-acceptance).
