# Product specification

Interaction Platform connects people through short invitations to interact. A person can send and receive. The app never asks about relationship roles. A casual reaction, a shared focus timer and an audience quiz use the same permission model.

## Journeys

1. A member chooses a handle and password. They connect a named desktop, choose allowed interaction types and learn about the visible tray icon, pause, Stop and Exit. Devices begin with no grants.
2. The owner selects a device, actions, an expiry and limits. They can add a PIN and choose one use. The resulting Open Link is a limited bearer capability. Share it once, optionally sharing the PIN separately. Multiple links can coexist.
3. A browser visitor opens the link without installing or registering. The panel shows only permitted options, live availability, limits and request status. The receiver can accept, decline, complete or dismiss. No request should start automatically.
4. Either party can stop a request. Suspension, revocation, expiry, a lost connection or an emergency closes the relevant work. Reconnecting never replays old interactions.
5. Members can invite one another, grant time-limited access in either direction, organize contacts, block people, run bounded flows and award positive points to willing participants. Local Playground works offline and uses the real desktop renderer.
6. Members can review recent events, remove individual sessions and devices or delete their account.

## Experience

Use neutral language, clear sender and recipient labels, an obvious safety control, accessible contrast, keyboard focus, light and dark themes, selectable accents, English and Polish. The desktop remains visible in the notification area while its main window is hidden. Incoming requests have a separate, dismissible surface. Local use does not depend on remote availability.

## Release gate

Demonstrate registration → device enrollment → scoped Open Link → hide to tray → anonymous browser request → local validation and visible consent → revoke or Stop → no subsequent execution → restore → Exit. Test against the real service. Windows 10 and 11 acceptance includes icon state, minimize, close, restore, receipt while hidden, tray stop, optional launch and minimized start, single instance, interruption, recovery and complete shutdown. Record machine and evidence for each check.

No paid tiers, payments, remote administration, arbitrary scripts, external media, background surveillance or hidden operation. Safety is unconditional. Replaceable branding and optional future features must stay outside the authorization path.
