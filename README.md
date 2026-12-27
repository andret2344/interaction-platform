<img src="web/public/mark.svg" alt="" width="58" height="58">

# Interaction Platform

Share a message, a quiz or a short break with someone at their desktop. The recipient chooses the device and allowed actions, decides on each invitation and can stop at any time. A guest needs only a browser and an Open Link.

**Development build for review.** The interface is available in English and Polish. The [verification record](docs/PROGRESS.md) distinguishes automated results from the [remaining Windows checks](docs/TESTING.md#windows-10-and-11-acceptance). Packages are unsigned. The project name and artwork are provisional. The owner has not selected a distribution license. The Windows package and the built web app include separate third-party notices.

[Try it locally](#start-the-local-service) · [Walkthrough](docs/WALKTHROUGH.md) · [Windows setup](docs/WINDOWS.md) · [Safety and privacy](docs/SECURITY.md) · [API](docs/API.md) · [Deployment](docs/DEPLOYMENT.md)

For review, open a successful GitHub Actions run on the development branch. **Check unsigned Windows package** provides the installer and portable ZIP under `windows-x64-unsigned`. **Check platform** provides the [Debian service archive](docs/DEPLOYMENT.md#1-build-on-a-trusted-linux-machine) under `service-bundle`. Both downloads expire after seven days. The local Compose setup builds the service directly from source.

![Dashboard showing one active invitation from a guest via Coffee break.](docs/screens/home.png)

## What you can do

| Start with | What happens |
| --- | --- |
| **Playground** | Run all 13 interaction types offline using the desktop's real controls and bundled effects. No account required. |
| **Open Links** | Pick a desktop, allowed types, lifetime, optional PIN and use limits. Remove individual permissions, end one visit, disable or revoke a link, or suspend them all. |
| **Connections** | Invite a friend, grant access in either direction, see presence, form a private group or block a member. Friendship alone grants no interaction access. |
| **Flows** | Connect a manual or task trigger to delays, decisions, requests and rewards. Preview alternate paths and stopping points. Validate, save, import, export, run and stop a graph. Each authorized step starts automatically and can be stopped. |
| **Rewards** | Opt in to personal points, redemptions and one-time achievements. Review the ledger. Opting out also removes point permissions. |
| **Safety Center** | Review sessions and activity, pause, stop requests and runs, and withdraw access. Desktop Stop works offline. |

## Get the source

Use Git to check out the dedicated development branch. If you already have the source, start in its root directory.

```sh
git clone --branch develop/interaction-platform https://github.com/andret2344/interaction-platform.git
cd interaction-platform
```

## Start the local service

Use a Linux container engine with Docker Compose 2.40+ and a current browser. Docker Desktop on Windows should be in Linux container mode. The receiver runs on the host. For offline Playground only, skip to [Run the desktop](#run-the-desktop).

**Windows PowerShell** from the repository root

```powershell
.\scripts\init-env.ps1
docker compose config --quiet
docker compose build migrate web
docker compose up -d --wait --wait-timeout 180
docker compose ps -a
Invoke-RestMethod http://127.0.0.1:5173/api/v1/health
```

**Linux or WSL** with OpenSSL

```sh
./scripts/init-env
docker compose config --quiet
docker compose build migrate web
docker compose up -d --wait --wait-timeout 180
docker compose ps -a
curl -fsS http://127.0.0.1:5173/api/v1/health
```

Expect `status` to be `ready`. The migration container exits with code zero. MySQL, Redis, HTTP, WebSocket and web services stay up. Go to [http://127.0.0.1:5173/register](http://127.0.0.1:5173/register) and create an account. Use the same origin in the browser and the receiver. A local link works on this computer only. For another person on a different network, use a properly configured [HTTPS host](docs/DEPLOYMENT.md). Keep the development ports private.

The initializer derives local passwords from secure random bytes and leaves an existing `.env` alone. Keep that file private and preserve it with the MySQL volume. [Configuration template](.env.example). Rebuild after changing source. Stop with `docker compose down` to keep your data.

## Run the desktop

For a portable build, verify the SHA-256 from a trusted source, extract the **whole** Windows x64 archive to a new folder and run `Interaction.Desktop.exe`. A self-contained build includes the runtime. See [building and installing on Windows](docs/WINDOWS.md) for the per-user installer, sign-in startup, removal and signing requirements.

To run from source install the .NET 10 SDK. On Windows 10 or 11 x64, run the following in PowerShell.

```powershell
dotnet restore desktop/Interaction.slnx --locked-mode
dotnet run --project desktop/Interaction.Desktop --framework net10.0-windows --no-restore
```

On Linux with a graphical session, X11 or XWayland, a StatusNotifier host, libnotify and PulseAudio compatibility libraries, use the portable Avalonia target.

```sh
dotnet restore desktop/Interaction.slnx --locked-mode
dotnet run --project desktop/Interaction.Desktop --framework net10.0 --no-restore
```

Minimize and **X** normally hide the main window in the tray. Requests can still arrive. Double-click the icon to return. Use **Exit application** to terminate the process. Close behavior is configurable. Launch at Windows sign-in, starting minimized and remembering a device are separate opt-ins. If no tray host is available, closing exits.

## Send the first invitation

1. On the desktop enter the local origin, account handle, password and a device name. Enable **Messages** and choose **Connect desktop**. Check for an online device in the web dashboard.
2. In web **Open Links**, create a short-lived link for that device and select **Message**. Copy the full URL while it is visible. The service cannot show its secret again.
3. Close the desktop window with **X**. Leave the receiver's icon in the tray. Open the URL in a private browser window on the same machine. Send a test message.
4. The message should appear automatically on the receiving computer in a dismissible window. Revoke the link from the owner browser while it is displayed. The window and guest session should close.
5. For an immediate local stop, use **Emergency stop** in the tray or app. An offline stop must reach the service before it can affect other devices. Check the browser Safety Center. Resuming interactions and enabling links are separate actions.
6. Double-click the icon to restore the window. Choose **Exit application** when finished. See [the complete acceptance scenario](docs/TESTING.md#live-guest-and-tray-acceptance).

## Optional sample data

With Python 3.11+ and the local development stack running, call `python3 scripts/demo.py --create` (use `python` on Windows). Open `.runtime/demo-accounts.json` privately for two generated sign-ins. Sam and Mika are friends. Sam has a group, two example flows, five points and two reward definitions. The script creates no remote access. Remove these accounts and the private file with `python3 scripts/demo.py --remove`. [Details and recovery](docs/DEPLOYMENT.md#optional-synthetic-members).

## Development map

| Path | Responsibility |
| --- | --- |
| [backend](backend) | PHP 8.4, Symfony 7.4 LTS components, Workerman, services, MySQL migrations, Redis coordination and PHPUnit tests |
| [desktop](desktop) | .NET 10 and Avalonia, independent receiver policy, Windows and Linux integration, Playground and xUnit tests |
| [web](web) | Vue 3, TypeScript, flow editor, guest panel, installable PWA, Vitest and Playwright |
| [contracts](contracts) | [OpenAPI 3.1](contracts/openapi.v1.json), [interaction catalog](contracts/catalog.v1.json), [flow schema](contracts/flow.v1.schema.json) and [examples](contracts/examples) |
| [infra](infra), [packaging](packaging) | Development images, nginx, conventional Debian installation and Windows setup |
| [scripts](scripts), [tests](tests), [.github/workflows](.github/workflows) | Setup, cleanup, package scripts, real-time and native checks, CI |

Read the [contributor guide](AGENTS.md) and [testing instructions](docs/TESTING.md) for a fast local development loop, isolated services and the full test matrix. Do not run negative tests against a shared service. Keep tokens, link fragments, PINs, account credentials and interaction contents out of logs and issue reports.

### Reference

* [Product journeys](docs/PRODUCT.md) · [Architecture](docs/ARCHITECTURE.md) · [Decisions](docs/DECISIONS.md)
* [API guide](docs/API.md) · [Real-time protocol](docs/REALTIME_PROTOCOL.md) · [Threat model](docs/THREAT_MODEL.md) · [Security and retention](docs/SECURITY.md)
* [Testing](docs/TESTING.md) · [Deployment](docs/DEPLOYMENT.md) · [Windows](docs/WINDOWS.md) · [Roadmap](docs/ROADMAP.md) · [Progress](docs/PROGRESS.md)
