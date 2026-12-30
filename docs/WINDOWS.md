# Yours Remotely for Windows

Target Windows 10 22H2 or Windows 11 x64 on a machine that receives security updates. Use the Windows-specific build. Its Windows Forms NotifyIcon supplies native double-click and balloon behavior, while Avalonia owns the main window and borderless effects. Ordinary startup, operation, installation and removal are per user.

Yours Remotely 0.3.0 uses the per-user installation identity introduced in 0.2.1. If you tested a build from 0.2.0 or earlier, exit and uninstall it before installing this one. The new installer does not claim that build's profile, saved credentials, startup entry or invitation scheme. Within the new identity, a reinstall preserves the profile and startup choice.

## Prepare a draft release

Routine pushes and pull requests run [platform checks](../.github/workflows/ci.yml) including desktop compilation, Windows DPAPI tests and the Linux tray scenarios. They do not package a Windows installer. [Prepare Yours Remotely for Windows](../.github/workflows/windows-package.yml) runs the platform suite for the selected revision, rebuilds the portable ZIP, tests setup, removal and the installed browser journey. Only the final job has permission to create a draft.

* **Version tag.** A maintainer can push a tag on a reviewed commit containing the workflow. Use `vX.Y.Z` or `vX.Y.Z-rc.N`, with X.Y.Z matching the desktop project and N starting at 1. For example, `v0.3.0-rc.1` stages a candidate for version 0.3.0. Pushing a tag makes the tag visible on GitHub. It works before the workflow reaches the default branch. The tag must still point at the tested commit when the draft is created.
* **Manual run.** Once the workflow is on the default branch, open **Actions → Prepare Yours Remotely for Windows → Run workflow** and select the source branch. Leave **Create a draft prerelease** checked to stage the project version at the selected commit. Clear it for an Actions download only. GitHub requires the workflow on the default branch to offer manual dispatch.
* **Review.** Open **Releases** as a maintainer. The draft includes the unsigned EXE, portable ZIP and one SHA-256 file for each. Check the commit, hashes and [manual checklist](TESTING.md#windows-10-and-11-acceptance). The build targets the local review service. The workflow never publishes, marks a package as latest, replaces existing release assets or signs binaries. A draft can remain after an interrupted upload. Inspect any existing draft before retrying or select a fresh candidate number.

A successful package job also keeps the files under **Artifacts → yours-remotely-windows-x64-unsigned** for seven days. The draft has its own copies. Approval of a public release, distribution terms and signing are separate owner decisions.

## Portable build

Install a current .NET 10 SDK and Python 3.11 or newer. From a PowerShell prompt in the repository root, run the following commands. The package script also runs a locked restore. The same script can cross-publish the ZIP on Linux using `python3`.

```powershell
dotnet restore desktop/YoursRemotely.slnx --locked-mode
dotnet build desktop/YoursRemotely.slnx -c Release --no-restore
dotnet test desktop/YoursRemotely.Tests -c Release --no-build
dotnet test desktop/YoursRemotely.Windows.Tests -c Release --no-build
python scripts/check-assets
python scripts/package-windows.py
```

The script verifies the x64 GUI executable's PE headers, checks the .NET and Windows Desktop runtime manifests and native dependencies, strips symbol files, collects dependency notices and reads every compressed ZIP entry back. All generated files go to the ignored `artifacts` directory. The runtime is bundled. No system-wide .NET installation is needed for an end user.

The [Windows workflow](../.github/workflows/windows-package.yml) builds the portable ZIP twice on the same runner and requires matching SHA-256 digests before running the installer checks. It lists both file digests, the source commit and the seven-day download in the run summary. Check the digest of the extracted setup executable or portable ZIP against the corresponding row. GitHub also computes a separate digest for the outer download.

ZIP entries use sorted paths, consistent file attributes and the UTC commit timestamp. A source archive without Git metadata uses the timestamp of `packaging/windows/setup.iss`. Set `SOURCE_DATE_EPOCH` to the original commit time in Unix seconds if that timestamp was lost on extraction. Toolchain changes can change the bytes. The smoke test checks an actual Inno Setup build. There is no guarantee that separate Inno invocations produce identical executables, and neither a digest nor a successful run supplies a publisher signature.

The optional emergency shortcut starts off. Settings can register Ctrl+Alt+Shift plus F8, F9 or F10 with Windows `RegisterHotKey`. A message-only window handles only the selected `WM_HOTKEY` combination. The app installs no keyboard hook. A conflict when changing keys preserves the previous binding, and a conflict at startup opens a warning. Stop is always available on the dashboard and tray. Exit and Off release the registration. The disposable installer test probes actual shortcut availability and posts the specific callback to this receiver while a preview runs. Check a physical keypress with another focused application on Windows as well.

For the current development version, compare the SHA-256 digest with a trusted copy before extracting. A checksum distributed with a build detects transfer damage. It cannot establish the publisher's identity.

```powershell
$zip = Resolve-Path .\artifacts\Yours-Remotely-0.3.0-win-x64-unsigned.zip
$expected = ((Get-Content "$zip.sha256") -split ' ')[0]
if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne $expected) { throw 'Checksum mismatch' }
$destination = Join-Path $env:LOCALAPPDATA 'Programs\Yours Remotely Portable'
Expand-Archive -LiteralPath $zip -DestinationPath $destination
Start-Process (Join-Path $destination 'YoursRemotely.Desktop.exe')
```

Keep the entire folder together. Exit before moving or replacing files. Portable builds do not register for startup automatically. If you enabled it, turn it off before moving a portable copy. Installed and portable copies share the same per-user settings. Windows DPAPI protects the enrollment and account credentials, bound to the exact service origin. **Remember on this PC** defaults to on. Turning it off in Settings makes the current session memory-only. A later sign-in creates a new named enrollment. Review unused devices and their links before removing them in Settings.

All packages from this development workflow are unsigned review builds for the local test service (`http://127.0.0.1:5173`). Normal Release builds use the HTTPS origin compiled from [the service configuration](../contracts/service-origin.txt). The configured origin is `https://yoursremotely.app`. There is no production deployment or user-facing environment selector. Use `-p:YoursRemotelyReview=true` for a Release-mode loopback review.

## Per-user installer

On Windows install Inno Setup 6 including its Polish translation. Check the tool's distribution terms before a public release. The compiler should be on PATH or in its default Program Files (x86) location.

```powershell
python scripts/package-windows.py --installer
Get-FileHash .\artifacts\*-setup.exe -Algorithm SHA256
```

Check the installer hash against a trusted value, then open the setup executable and choose English or Polish. It installs under the current user's local Programs folder and adds Start menu shortcuts. On a new installation the startup checkbox is selected and explains the tray launch. Clear it to opt out. Settings can change it at any time. Reinstalling over the same application respects the current Windows Run entry, including deliberate absence, and retains the profile. No signing step runs.

The sole automatic command is the quoted installed executable followed by `--startup` in the current user's Windows Run key. It starts in the tray, reconnects if remembered and preserves local vetoes. A missing notification area or unreadable profile forces a visible window. Repeated startup launches leave the running instance undisturbed. Manual launches normally open the dashboard. **Start minimized when opened manually** is independent.

The installer registers the `yours-remotely` URL scheme in the current user's Classes key when available. It leaves another handler intact. The browser asks before presenting the final **Open Yours Remotely** link. Dismiss the offer or decline the Windows prompt to continue on the web. If no handler is installed the page remains usable. A portable ZIP does not register a handler.

The protocol handler supplies `--invite` and exactly one quoted URI to the packaged executable. The client accepts only the fixed invitation scheme, host, path and one-use code described in [the API](API.md#optional-web-to-desktop-handoff). A current-user pipe forwards only an Open byte or the validated code to the first instance. No URL selects a server, runs a command, modifies startup or grants permissions. A social invitation requires account confirmation. Guests can use the same anonymous visit on either surface. Back returns to the dashboard. **End visit** ends the visit on both surfaces.

The [package workflow](../.github/workflows/windows-package.yml) builds both formats and runs an installation smoke test on a fresh Windows runner. Windows UI Automation checks safety controls at a compact window size, offline Playground cancellation and startup controls. The test tracks the receiver's icon rectangle via `Shell_NotifyIconGetRect` across close and minimize and verifies removal after Exit. It also drops only this installation's icon registration while the window is hidden and checks that the dashboard, safety controls and icon return. This exercises loss of the registration while Explorer is still running.

The harness simulates Explorer's double-click and context-menu callbacks for this process's registered icon only. It checks the owning process, executable and shell registration first. The callback value and first icon ID depend on the packaged [Windows Forms NotifyIcon implementation](https://github.com/dotnet/winforms/blob/v10.0.16/src/System.Windows.Forms/System/Windows/Forms/NotifyIcon.cs). Recheck them when upgrading the runtime. No global input is sent. UI Automation then locates and invokes items in the real receiver menu. The offline checks cover its read-only status, Pause, Resume, Settings, Open and dashboard restoration. A person still needs to check visual presentation and physical gestures on Windows client editions.

On an enrolled receiver, **Updating safety** means the desktop is waiting for its current policy. Resume and Enable require both a confirmed change and a fresh connection. Choose them only when ready. Pause, emergency Stop and Exit remain independent of that wait.

The test checks for the app's public status when Explorer exposes it to UI Automation. If needed, the disposable runner invokes the standard overflow control when available. A missing accessibility entry is reported and leaves icon visibility for manual review. The workflow retains the unsigned packages for seven days after both the installation and live service checks pass. The machine is discarded. The separate draft job runs only after successful platform and package checks.

## Hosted Windows service check

The Windows package workflow also checks the Windows transport with a real, local service. A Linux job builds the project's development API image and adds the official Redis 7 server and a test-only launcher. The resulting filesystem is a temporary workflow input retained for one day. It contains no local configuration or test credentials. Download `yours-remotely-windows-x64-unsigned` for the receiver. Ignore the test filesystem.

The [service check](../packaging/windows/qa/verify-service.ps1) runs only on a fresh GitHub-hosted Windows worker. It verifies the filesystem digest from the same workflow, checks the required ports are free and initializes a separate loopback MySQL database. The API, gateway and cache run under an unprivileged user in a temporary WSL 1 distribution with Windows drive mounting and command interoperation disabled. WSL 1 shares the machine's loopback interface. The browser build runs on Windows. The receiver tests include enrollment, guest authorization, live WebSocket delivery of all types, cancellation and result validation.

The [browser test](../web/e2e/windows.spec.ts) then starts a fresh installation from the same package and registers a synthetic owner in Chrome. It sends credentials through an anonymous pipe to a [Windows UI Automation driver](../packaging/windows/qa/guest-delivery.ps1) that targets only the installed process. The driver allows messages and reactions, closes the dashboard and checks that the shell still has its icon. The test uses four browser visits.

1. Disable and enable Open Links through the tray. Check both changes from the owner's authenticated session. A message-only link hides reactions. A permitted message opens automatically. Revoking the link removes the effect and ends the visit.
2. The owner withdraws message access on a two-permission link while the message is visible. The message must disappear. A stale message submission must fail. The same guest can still offer a reaction and the receiver can stop it from Playground. The driver checks the guest source and the passive surface flags.
3. Interrupt and restore the connection during another message. Check for replay and stop the next message with the tray menu. Verify cancellations, invalidated visits, paused state and dashboard restoration. Enable remembered access after testing opt-out. Check that the installer startup opt-out is unchanged and that tray Exit removes the icon.
4. Resume the account from the web. Reinstall over the protected profile and check that local Stop and the startup opt-out survived. Simulate sign-in startup, then restore the dashboard. Verify the same device connects with its veto intact. Remove it on the web and verify the protected credential disappears. Another restart requires fresh sign-in and keeps the local pause.

The installed protocol checks exercise Explorer dispatch into a hidden receiver, guest sending with cancellation from the browser, then a cold Friend Link launch, registration without permission questions and Group Link acceptance in the same running process. No handoff token is logged. This arrangement belongs to CI. The [manual matrix](TESTING.md#windows-10-and-11-acceptance) still applies to Windows client editions. Automation cannot certify physical double-click, actual Windows sign-in, client taskbar placement or changes between physical monitors.

## Use, stop and removal

1. **Playground** runs without a server. Register or sign in from the desktop or browser. A new computer starts with no permitted types. After sign-in, choose permitted types in **Permissions**, then explicitly grant access in **People** or **Links**. Authorized interactions start automatically.
2. **X** and **Minimize** hide the window in the notification area by default. Windows may place its icon in the overflow area. If the taskbar or this receiver's registration cannot be confirmed, the receiver stays visible and closing exits. A hidden receiver reopens at the next four-second check if the icon is missing. It attempts to restore the icon and keeps the window open. Double-click the icon to restore a hidden dashboard. Change close behavior in Settings. You can turn off launch at Windows sign-in and remembered credentials separately.
3. **Emergency stop** works in the main app and tray. Use **Playground** to stop one running interaction or all current effects. A local-only notice means the service has yet to confirm the change. Check the browser Safety Center on a connected device before exiting, particularly during an outage. **Exit application** terminates the receiver. Closing to tray keeps receiving enabled.
4. To remove the app, disconnect the device or revoke it in web Settings. Choose Exit and uninstall in Windows Installed apps. The installer removes its own startup entry and the app's local preference files. For a portable copy, delete the extracted folder and remove the preference files in `%LOCALAPPDATA%\YoursRemotely` if desired. Portable and installed copies share this Windows user's profile. Local removal does not delete the service account.
5. Check the [Windows acceptance checklist](TESTING.md#windows-10-and-11-acceptance) on both Windows versions. Desktop visibility, actual notification settings, audio devices and unexpected network loss require interactive verification.

### When the receiver needs a restart

**Restart required** means this session has reached the limit of remembered invitations. New requests are blocked and any active ones have closed. The tray and dashboard still support local Stop. Check the Safety Center for service confirmation of any pending change. Choose **Exit application**, then open the receiver again. Closing the window with **X** normally keeps the same session in the tray. If you turned off Remember on this PC, reconnect manually and review old enrollment permissions in web Settings.

### When a setting cannot be saved

A blocked save does not undo a local pause or Stop. The receiver warns you and shows the dashboard. It retries the current settings up to three times at four-second checks, then tries again at Exit if still needed. If the warning persists, check the account in web Safety Center and confirm that the service received Stop. Check disk space and access to the profile folder before restarting.

An interrupted replacement may leave `preferences.json.new` alongside an older file. On startup the receiver disregards both files, stays visible, pauses locally, suspends links here and skips automatic connection. This also applies to an unreadable or inconsistent profile, including a file missing any safety field, the permissions list or the choice to remember sign-in. Turning off Remember on this PC prevents restoration even if an old encrypted credential remains in the file.

After a profile error, review your account, retire any old enrollment in web Settings and reconnect manually. An offline account change still needs service confirmation.

## Before distribution

The owner must choose distribution terms and authorize a signing identity. Use an organization-controlled Authenticode certificate, a protected signing service or hardware-backed private key and a trusted timestamp service. Sign and verify the executable before archiving or compiling the installer. Sign and verify the installer afterward, then generate fresh hashes. Do not commit any private key, token or password. Do not tell users to disable SmartScreen, antivirus or system protections. This repository contains no signing credentials or self-issued signing certificates.
