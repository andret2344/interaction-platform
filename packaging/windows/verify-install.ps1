# Run only on a fresh Windows CI runner. Never replace a user's installation or preferences.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This destructive installation test is restricted to a disposable GitHub-hosted runner.'
}
$targets = @(Get-ChildItem (Join-Path $PSScriptRoot '..\..\artifacts') -Filter '*-setup.exe')
if ($targets.Count -ne 1) { throw 'Expected one installer.' }
$setup = $targets[0].FullName
if ((Get-FileHash $setup -Algorithm SHA256).Hash -ne ((Get-Content "$setup.sha256") -split ' ')[0]) {
    throw 'Installer checksum mismatch.'
}
$folder = Join-Path $env:RUNNER_TEMP ('interaction-smoke-' + [guid]::NewGuid().ToString('N'))
$profileFolder = Join-Path $env:LOCALAPPDATA 'InteractionPlatform'
$startupKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
function Get-InteractionStartup {
    Get-ItemPropertyValue -Path $startupKey -Name InteractionPlatform -ErrorAction SilentlyContinue
}
if ((Test-Path $profileFolder) -or (Get-InteractionStartup) -or
    (Get-Process 'Interaction.Desktop' -ErrorAction SilentlyContinue)) {
    throw 'Expected an empty desktop profile.'
}
function Wait-InteractionState([scriptblock] $Condition, [string] $Failure) {
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    do {
        if (& $Condition) { return }
        Start-Sleep -Milliseconds 200
    } while ($timer.Elapsed.TotalSeconds -lt 20)
    throw $Failure
}
Add-Type -Name InteractionShell -Namespace Test -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling=true)]
public static extern System.IntPtr FindWindowW(string className, string title);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool ShowWindowAsync(System.IntPtr window, int command);
'@
$exe = Join-Path $folder 'Interaction.Desktop.exe'
$app = $null
try {
    $install = Start-Process -FilePath $setup -Wait -PassThru -ArgumentList @(
        '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', '/LANG=english', ('/DIR="' + $folder + '"'))
    if ($install.ExitCode -ne 0 -or !(Test-Path $exe)) { throw 'Setup failed.' }
    if (Get-InteractionStartup) { throw 'Setup enabled auto-start.' }
    $app = Start-Process -FilePath $exe -PassThru
    Wait-InteractionState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Dashboard did not appear.'
    function Restore-InteractionWindow {
        $second = Start-Process -FilePath $exe -PassThru
        if (!$second.WaitForExit(7000) -or $second.ExitCode -ne 0) { throw 'Second instance did not hand off.' }
        Wait-InteractionState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Second launch did not restore the first window.'
    }
    $hasTray = [Test.InteractionShell]::FindWindowW('Shell_TrayWnd', $null) -ne [IntPtr]::Zero
    if (!$app.CloseMainWindow()) { throw 'Could not close the dashboard.' }
    if ($hasTray) {
        Wait-InteractionState { $app.Refresh(); $app.MainWindowHandle -eq 0 } 'Close did not hide the dashboard.'
        if ($app.HasExited) { throw 'Default close terminated the application.' }
        Restore-InteractionWindow
        if (![Test.InteractionShell]::ShowWindowAsync($app.MainWindowHandle, 6)) { throw 'Minimize request failed.' }
        Wait-InteractionState { $app.Refresh(); $app.MainWindowHandle -eq 0 } 'Minimize did not hide the dashboard.'
        if ($app.HasExited) { throw 'Minimize terminated the application.' }
        Restore-InteractionWindow
        Write-Output 'Shell present. Close and minimize hid the window and both second launches restored it.'
    } else {
        if (!$app.WaitForExit(10000) -or $app.ExitCode -ne 0) { throw 'Missing shell must prevent hidden operation.' }
        $app = Start-Process -FilePath $exe -PassThru
        Wait-InteractionState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Relaunch did not show the dashboard.'
        Restore-InteractionWindow
        Write-Output 'No shell. Verified safe close and visible relaunch. Tray hiding still needs an Explorer session.'
    }

    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
    $name = [System.Windows.Automation.AutomationElement]::NameProperty
    $match = [System.Windows.Automation.PropertyCondition]::new($name, 'Exit application')
    $exitButton = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $match)
    if (!$exitButton) { throw 'The accessible Exit action was not found.' }
    $exitButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    if (!$app.WaitForExit(10000) -or $app.ExitCode -ne 0) { throw 'Explicit Exit failed.' }
    if (Get-InteractionStartup) { throw 'Auto-start was enabled without a choice.' }
} finally {
    if ($app -and !$app.HasExited) { $app.Kill(); $app.WaitForExit() }
    $uninstaller = Join-Path $folder 'unins000.exe'
    if (Test-Path $uninstaller) {
        $remove = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru -Wait
        if ($remove.ExitCode -ne 0) { throw 'Uninstall failed.' }
    }
}
if ((Test-Path $exe) -or (Test-Path (Join-Path $profileFolder 'preferences.json')) -or (Get-InteractionStartup)) {
    throw 'Installation, startup or preferences remained after uninstall.'
}
Write-Output 'Setup, launch, close policy, single-instance enforcement, explicit Exit and uninstall passed.'
