# The installer harness owns the receiver and guarantees removal in its finally block.
# Browser signals and synthetic inputs arrive only on stdin. Never echo control values.
$ErrorActionPreference = 'Stop'
if (!$Live -or $env:IP_WINDOWS_TRAY -ne '1' -or $env:GITHUB_ACTIONS -ne 'true' -or
    $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:IP_TEST_ORIGIN -cne 'http://127.0.0.1:5173' -or
    ![Console]::IsInputRedirected -or !$app -or $app.Path -ne $exe) {
    throw 'Expected an installed receiver in the isolated Windows test.'
}

function Read-BrowserInput([string] $Pattern) {
    $line = [Console]::In.ReadLine()
    if (!$line -or $line -cnotmatch $Pattern) { throw 'Unexpected or missing browser signal.' }
    return $line
}
function Confirm-Step([string] $Name) {
    [Console]::Out.WriteLine("verified $Name")
    [Console]::Out.Flush()
}
function Set-ReceiverField([string] $Name, [string] $Value, [bool] $Secret = $false) {
    $type = [System.Windows.Automation.ControlType]::Edit
    Wait-InteractionState { Find-InteractionControl $Name $type $main } "Missing $Name field."
    $field = Find-InteractionControl $Name $type $main
    if (!$field.Current.IsEnabled -or $field.Current.IsPassword -ne $Secret) { throw 'Unexpected field state.' }
    $field.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Value)
}
function Assert-DashboardHidden {
    if ($app.HasExited -or [Test.InteractionShell]::IsWindowVisible($main) -or
        ![Test.InteractionShell]::HasIconBounds($iconOwner)) {
        throw 'Expected the receiver in the tray with a hidden dashboard.'
    }
}
function Find-Delivery {
    Find-InteractionWindow "Interaction $([char]0x00b7) Interaction Platform"
}
function Wait-GuestDelivery {
    Wait-InteractionState { (Find-Delivery) -ne [IntPtr]::Zero } 'Missing interaction.'
    $window = Find-Delivery
    Wait-InteractionState {
        Test-InteractionControls $window @('Dismiss', 'Emergency stop')
    } 'Missing interaction controls.'
    Assert-DashboardHidden
    $text = [System.Windows.Automation.ControlType]::Text
    if (!(Find-InteractionControl 'Guest via Coffee break' $text $window)) { throw 'Missing guest source.' }
    return $window
}
function Assert-Delivery([string] $Step) {
    $message = Read-BrowserInput '^[a-f0-9]{32}$'
    $window = Wait-GuestDelivery
    $text = [System.Windows.Automation.ControlType]::Text
    $button = [System.Windows.Automation.ControlType]::Button
    if ((Find-InteractionControl 'Accept' $button $window) -or (Find-InteractionControl 'Decline' $button $window)) {
        throw 'Unexpected per-interaction consent prompt.'
    }
    Wait-InteractionState {
        $body = Find-InteractionControl $message $text $window
        $body -and !$body.Current.IsOffscreen -and $body.Current.BoundingRectangle.Width -gt 0 -and
            (Test-InteractionControls $window @('Done', 'Dismiss', 'Emergency stop'))
    } 'Missing automatic message or safety controls.'
    Assert-DashboardHidden
    Confirm-Step $Step
}
function Confirm-Withdrawal([string] $Step) {
    Wait-InteractionState { (Find-Delivery) -eq [IntPtr]::Zero } 'Interaction remained after withdrawal.'
    Assert-DashboardHidden
    Confirm-Step $Step
}

$app.Refresh()
$main = $app.MainWindowHandle
Wait-InteractionState {
    [Test.InteractionShell]::FindIconOwner($main, $app.Id) -ne [IntPtr]::Zero
} 'Shell did not return this receiver icon.'
$iconOwner = [Test.InteractionShell]::FindIconOwner($main, $app.Id)
Confirm-Step 'ready'
$origin = $env:IP_TEST_DESKTOP_ORIGIN
if ($origin -cnotmatch '^http://127\.0\.0\.1:[0-9]{4,5}$') { throw 'Invalid relay.' }
if (([uri]$origin).Port -lt 1024) { throw 'Invalid relay port.' }
Set-ReceiverField 'Handle' (Read-BrowserInput '^browser_[a-f0-9]{10}$')
Set-ReceiverField 'Password' (Read-BrowserInput '^[a-f0-9]{32}$') $true
if ((Find-InteractionControl 'Messages' ([System.Windows.Automation.ControlType]::CheckBox) $main) -or
    (Find-InteractionControl 'Reactions' ([System.Windows.Automation.ControlType]::CheckBox) $main)) {
    throw 'Sign-in must not display permission choices.'
}
Invoke-InteractionButton 'Sign in' $main
Wait-InteractionState { Find-InteractionControl 'Review permissions' ([System.Windows.Automation.ControlType]::Button) $main } 'Enrollment failed.'
if (!(Get-InteractionPreference).encryptedDevice) { throw 'Device was not remembered securely.' }
Confirm-Step 'enrolled'
$null = Read-BrowserInput '^configure$'
Invoke-InteractionButton 'Review permissions' $main
Set-InteractionOption 'Message' $true
Set-InteractionOption 'Reaction' $true
Invoke-InteractionButton 'Save permissions' $main
Wait-InteractionState { (Get-InteractionPreference).permissions.Count -eq 2 } 'Missing local scope.'
Invoke-InteractionButton 'Settings' $main
Set-InteractionOption 'Remember on this PC' $false
Wait-InteractionState { !(Get-InteractionPreference).encryptedDevice } 'Device was remembered despite opting out.'
Invoke-InteractionButton 'Dashboard' $main
Confirm-Step 'permitted'

$null = Read-BrowserInput '^hide$'
if (!$app.CloseMainWindow()) { throw 'Could not close the enrolled dashboard.' }
Wait-InteractionState { ![Test.InteractionShell]::IsWindowVisible($main) } 'Dashboard still visible.'
Assert-DashboardHidden
Confirm-Step 'hidden'
$null = Read-BrowserInput '^disable$'
Invoke-InteractionTray 'Disable Open Links' 'Connected'
Confirm-Step 'links-off'
$null = Read-BrowserInput '^enable$'
Invoke-InteractionTray 'Enable Open Links' 'Connected'
Confirm-Step 'links-on'
Assert-Delivery 'displayed'
Confirm-Withdrawal 'revoked'
Assert-Delivery 'before-cut'
Confirm-Withdrawal 'narrowed'
$null = Read-BrowserInput '^dismiss$'
$reaction = Wait-GuestDelivery
$heading = 'Reaction'
if (!(Find-InteractionControl $heading ([System.Windows.Automation.ControlType]::Text) $reaction)) {
    throw 'Expected only a reaction interaction.'
}
Invoke-InteractionButton 'Dismiss' $reaction
Confirm-Withdrawal 'dismissed'
Assert-Delivery 'before-loss'
Confirm-Withdrawal 'offline'
$null = Read-BrowserInput '^reconnected$'
Assert-DashboardHidden
if ((Find-Delivery) -ne [IntPtr]::Zero) { throw 'Interaction replayed after reconnect.' }
Confirm-Step 'no-replay'
Assert-Delivery 'after-recovery'
$null = Read-BrowserInput '^stop$'
Invoke-InteractionTray 'Emergency stop' 'Interaction active'
Confirm-Withdrawal 'stopped'

$null = Read-BrowserInput '^restore$'
Restore-InteractionFromTray
Wait-InteractionState {
    Test-InteractionControls $app.MainWindowHandle @('Resume', 'Emergency stop', 'Exit application')
} 'Restored dashboard did not show the paused state.'
Confirm-Step 'restored'
$null = Read-BrowserInput '^remember$'
Invoke-InteractionButton 'Settings' $main
Set-InteractionOption 'Remember on this PC' $true
Wait-InteractionState {
    $saved = Get-InteractionPreference
    $saved.encryptedDevice -and $saved.safety.paused -and $saved.safety.linksOff -and !$saved.safety.pendingStop
} 'Expected a protected enrollment and confirmed local Stop.'
if (Get-InteractionStartup) { throw 'Remembering a device must not enable startup.' }
Confirm-Step 'remembered'
if (!$app.CloseMainWindow()) { throw 'Could not hide the receiver for tray Exit.' }
Wait-InteractionState { ![Test.InteractionShell]::IsWindowVisible($main) } 'Dashboard remained visible before tray Exit.'
Invoke-InteractionTray 'Exit application' 'Paused'
if (!$app.WaitForExit(10000) -or $app.ExitCode -ne 0) { throw 'Tray Exit failed.' }
Wait-InteractionState { ![Test.InteractionShell]::HasIconBounds($iconOwner) } 'Tray icon remained after Exit.'
Confirm-Step 'exited'

# The account will have resumed elsewhere. Only an explicit local choice can lift the veto.
$null = Read-BrowserInput '^restart$'
$preferences = Join-Path $profileFolder 'preferences.json'
$protectedBefore = (Get-FileHash $preferences).Hash
Install-InteractionApp
if ((Get-InteractionStartup) -or (Get-FileHash $preferences).Hash -ne $protectedBefore) {
    throw 'Reinstall changed the protected profile or overrode installation opt-out.'
}
$app = Start-Process -FilePath $exe -ArgumentList '--startup' -PassThru
if (!$app.WaitForInputIdle(12000)) { throw 'Remembered sign-in did not start.' }
Start-Sleep -Milliseconds 1200
$app.Refresh()
if ($app.HasExited -or $app.MainWindowHandle -ne 0) { throw 'Remembered startup did not stay in tray.' }
Restore-InteractionWindow
Wait-InteractionState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Missing remembered dashboard.'
$main = $app.MainWindowHandle
Wait-InteractionState {
    (Test-InteractionControls $main @('Resume', 'Emergency stop', 'Exit application')) -and
        (Find-InteractionControl 'Manage Open Links' ([System.Windows.Automation.ControlType]::Button) $main)
} 'A remembered, connected receiver must retain local Stop.'
if ((Find-Delivery) -ne [IntPtr]::Zero) { throw 'Interaction replayed after relaunch.' }
Confirm-Step 'remembered-restart'

$null = Read-BrowserInput '^blocked$'
if ((Find-Delivery) -ne [IntPtr]::Zero -or
    !(Test-InteractionControls $main @('Resume', 'Emergency stop', 'Exit application'))) {
    throw 'The local veto did not survive a fresh interaction.'
}
Confirm-Step 'vetoed'

$null = Read-BrowserInput '^removed$'
Wait-InteractionState {
    $saved = Get-InteractionPreference
    $saved -and !$saved.encryptedDevice -and $saved.safety.paused -and $saved.safety.linksOff -and
        (Find-InteractionControl 'Reconnect' ([System.Windows.Automation.ControlType]::Button) $main)
} 'Revocation must remove the remembered device and keep local Stop.'
Exit-InteractionApp
$app = Start-Process -FilePath $exe -PassThru
Wait-InteractionState {
    $app.Refresh()
    $app.MainWindowHandle -ne 0 -and
        (Test-InteractionControls $app.MainWindowHandle @('Resume', 'Emergency stop', 'Exit application')) -and
        (Find-InteractionControl 'Sign in' ([System.Windows.Automation.ControlType]::Button) $app.MainWindowHandle)
} 'Expected a fresh sign-in after removal.'
Exit-InteractionApp
Confirm-Step 'forgotten'
