<img src="web/public/mark.svg" alt="" width="58" height="58">

# Yours Remotely

Share a message, a quiz or a short break with someone at their desktop. You choose which computer can receive each type and who may send it. Allowed interactions start automatically. You can dismiss one or stop everything at any time. A guest needs only a browser and an Open Link.

**Development build for review.** The interface is available in English and Polish. The [verification record](docs/PROGRESS.md) distinguishes automated results from the [remaining Windows checks](docs/TESTING.md#windows-10-and-11-acceptance). Packages are unsigned. The owner has not selected a distribution license. The Windows package and the built web app include separate third-party notices.

[Try it locally](#start-the-local-service) · [Walkthrough](docs/WALKTHROUGH.md) · [Windows setup](docs/WINDOWS.md) · [Safety and privacy](docs/SECURITY.md) · [API](docs/API.md) · [Deployment](docs/DEPLOYMENT.md)

See [current downloads and checksums](docs/PROGRESS.md#current-review-status) or open a successful GitHub Actions run on the development branch. **Check Yours Remotely for Windows** provides the installer and portable ZIP under `yours-remotely-windows-x64-unsigned`. **Check Yours Remotely** provides the [Debian service archive](docs/DEPLOYMENT.md#1-build-on-a-trusted-linux-machine) under `yours-remotely-service-bundle`. Both downloads expire after seven days. The local Compose setup builds the service directly from source.

![A guest message is running on the connected desktop through the Coffee break link.](docs/screens/home.png)

## What you can do

| Start with | What happens |
| --- | --- |
| **Playground** | Run all 13 interaction types offline using the desktop's real controls and bundled effects. No account required. |
| **Open Links** | Pick a desktop, allowed types, lifetime, optional PIN and use limits. Remove individual permissions, end one visit, disable or revoke a link, or suspend them all. |
| **People and Connections** | Share a Friend Link or Group Link. Accepting a social invitation gives no interaction access. Choose people, a receiving computer, types and limits separately. |
| **Permissions** | Set the local list after signing in. Save a preset and copy it to a friend, selected group members or a guest link. Editing a preset leaves grants unchanged. |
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

Expect `status` to be `ready`. The migration container exits with code zero. MySQL, Redis, mail, HTTP, WebSocket and web services stay up. Create an account directly in the desktop app or [in the browser](http://127.0.0.1:5173/register). Both use the same service. A local review link works on this computer only. Keep the development ports private.

The [configured production origin](contracts/service-origin.txt) is `https://yoursremotely.app`. The service has not been deployed there. The production client derives its API, WebSocket and browser URLs from it. Debug builds and unsigned review packages use loopback. There is no address field in the app. See [configuration](docs/DEPLOYMENT.md) before preparing a production build.

The initializer derives local passwords from secure random bytes and leaves an existing `.env` alone. Keep that file private and preserve it with the MySQL volume. [Configuration template](.env.example). Rebuild after changing source. Stop with `docker compose down` to keep your data.

## Run the desktop

For a portable build, verify the SHA-256 from a trusted source, extract the **whole** Windows x64 archive to a new folder and run `YoursRemotely.Desktop.exe`. A self-contained build includes the runtime. See [building and installing on Windows](docs/WINDOWS.md) for the per-user installer, sign-in startup, removal and signing requirements.

To run from source install the .NET 10 SDK. On Windows 10 or 11 x64, run the following in PowerShell.

```powershell
dotnet restore desktop/YoursRemotely.slnx --locked-mode
dotnet run --project desktop/YoursRemotely.Desktop --framework net10.0-windows --no-restore
```

On Linux with a graphical session, X11 or XWayland, a StatusNotifier host, libnotify and PulseAudio compatibility libraries, use the portable Avalonia target.

```sh
dotnet restore desktop/YoursRemotely.slnx --locked-mode
dotnet run --project desktop/YoursRemotely.Desktop --framework net10.0 --no-restore
```

Minimize and **X** normally hide the main window in the tray. Requests can still arrive. Double-click the icon to return. Use **Exit application** to terminate the process. Close behavior is configurable. New Windows installations start in the tray at sign-in by default. You can opt out during setup or change this in Settings. The Windows client remembers the session by default using current-user DPAPI. Disable it on a shared computer. If no tray host is available, closing exits.

## Send the first invitation

1. Choose **Create an account** or **Sign in** on desktop. Every new computer starts with no interaction permissions. Open **Permissions** after signing in, select **Message** and choose **Save permissions**.
2. Use **New Open Link** on the desktop or sign in to the same account on the web and choose **Open Links**. Select **Message** and review the limits. Creating the link authorizes automatic starts within those limits. Copy the full URL now. The service cannot display its secret again.
3. Close the desktop window with **X**. Leave the receiver's icon in the tray. Open the URL in a private browser window on the same machine. Send a test message.
4. The message should appear automatically on the receiving computer in a dismissible window. Revoke the link in **Links** on desktop or **Open Links** in the owner browser while it is displayed. The window and guest session should close.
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
