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
function Get-InteractionStartup {
    # After opt-out the key may exist with no matching value. Windows PowerShell can throw for that case.
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Microsoft\Windows\CurrentVersion\Run')
    if ($key) {
        try { $key.GetValue('InteractionPlatform', $null) } finally { $key.Dispose() }
    }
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
    function Find-InteractionControl([string] $Label, [System.Windows.Automation.ControlType] $Type) {
        $app.Refresh()
        if ($app.HasExited -or $app.MainWindowHandle -eq 0) { return }
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Label),
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, $Type))
        $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    }
    function Invoke-InteractionButton([string] $Label) {
        $type = [System.Windows.Automation.ControlType]::Button
        Wait-InteractionState { Find-InteractionControl $Label $type } "Missing button $Label"
        $button = Find-InteractionControl $Label $type
        $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    }
    function Set-InteractionOption([string] $Label, [bool] $Enabled) {
        $type = [System.Windows.Automation.ControlType]::CheckBox
        Wait-InteractionState { Find-InteractionControl $Label $type } "Missing setting $Label"
        $toggle = (Find-InteractionControl $Label $type).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        $wanted = if ($Enabled) { 'On' } else { 'Off' }
        if ($toggle.Current.ToggleState.ToString() -eq $wanted) { throw "Unexpected initial state for $Label" }
        $toggle.Toggle()
        Wait-InteractionState { $toggle.Current.ToggleState.ToString() -eq $wanted } "Setting failed to change $Label"
    }
    function Exit-InteractionApp {
        Invoke-InteractionButton 'Exit application'
        if (!$app.WaitForExit(10000) -or $app.ExitCode -ne 0) { throw 'Explicit Exit failed.' }
    }
    function Get-InteractionPreference {
        $path = Join-Path $profileFolder 'preferences.json'
        if (Test-Path $path) { Get-Content -LiteralPath $path -Raw | ConvertFrom-Json }
    }

    # Use the packaged app's real accessibility surface on a disposable Windows runner.
    Invoke-InteractionButton 'Emergency stop'
    Wait-InteractionState { (Get-InteractionPreference).safety.paused } 'Offline Stop was not persisted.'
    Invoke-InteractionButton 'Resume'
    Wait-InteractionState { (Get-InteractionPreference).safety.paused -eq $false } 'Offline resume was not persisted.'
    Invoke-InteractionButton 'Settings'
    $startup = 'Launch when I sign in to Windows'
    Set-InteractionOption $startup $true
    Wait-InteractionState { (Get-InteractionStartup) -eq ('"' + $exe + '"') } 'Incorrect per-user startup target.'
    Set-InteractionOption $startup $false
    Wait-InteractionState { !(Get-InteractionStartup) } 'Startup remained enabled after opt-out.'
    Write-Output 'Offline Stop, resume and opt-in per-user startup registration passed.'
    if ($hasTray) {
        $minimized = 'Start minimized in the tray'
        $closing = 'Close to the tray instead of exiting'
        Set-InteractionOption $minimized $true
        Wait-InteractionState { (Get-InteractionPreference).startMinimized } 'Start minimized preference not saved.'
        Exit-InteractionApp
        $app = Start-Process -FilePath $exe -PassThru
        if (!$app.WaitForInputIdle(12000)) { throw 'The packaged receiver did not start.' }
        Start-Sleep -Milliseconds 1200
        $app.Refresh()
        if ($app.HasExited -or $app.MainWindowHandle -ne 0) { throw 'Start minimized did not hide the main window.' }
        Restore-InteractionWindow
        Invoke-InteractionButton 'Settings'
        Set-InteractionOption $minimized $false
        Set-InteractionOption $closing $false
        Wait-InteractionState {
            $settings = Get-InteractionPreference
            $settings -and !$settings.startMinimized -and !$settings.closeToTray
        } 'Close behavior was not saved.'
        if (!$app.CloseMainWindow() -or !$app.WaitForExit(10000) -or $app.ExitCode -ne 0) { throw 'Close-to-exit failed.' }
        $app = Start-Process -FilePath $exe -PassThru
        Wait-InteractionState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Dashboard did not return after disabling start minimized.'
        Write-Output 'Start minimized, restoration, close-to-exit and normal relaunch passed.'
    }
    Exit-InteractionApp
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
