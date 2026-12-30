# The installer harness owns the receiver and guarantees removal in its finally block.
# Browser signals and synthetic inputs arrive only on stdin. Never echo control values.
$ErrorActionPreference = 'Stop'
if (!$Live -or $env:YR_WINDOWS_TRAY -ne '1' -or $env:GITHUB_ACTIONS -ne 'true' -or
    $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:YR_TEST_ORIGIN -cne 'http://127.0.0.1:5173' -or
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
function Open-YoursRemotelyProtocol {
    Assert-YoursRemotelyProtocol
    $code = Read-BrowserInput '^h_[a-zA-Z0-9_-]{43}$'
    $launch = [Diagnostics.ProcessStartInfo]::new('yours-remotely://invite/' + $code)
    $launch.UseShellExecute = $true
    [Diagnostics.Process]::Start($launch)
}
function Restore-YoursRemotelyInvitation {
    $secondary = Open-YoursRemotelyProtocol
    if (!$secondary -or !$secondary.WaitForExit(8000) -or $secondary.ExitCode -ne 0) { throw 'Failed to forward invitation.' }
    Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -eq $main } 'Expected the original dashboard.'
}
function Set-ReceiverField([string] $Name, [string] $Value, [bool] $Secret = $false) {
    $type = [System.Windows.Automation.ControlType]::Edit
    Wait-YoursRemotelyState { Find-YoursRemotelyControl $Name $type $main } "Missing $Name field."
    $field = Find-YoursRemotelyControl $Name $type $main
    if (!$field.Current.IsEnabled -or $field.Current.IsPassword -ne $Secret) { throw 'Unexpected field state.' }
    $field.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Value)
}
function Assert-DashboardHidden {
    if ($app.HasExited -or [Test.YoursRemotelyShell]::IsWindowVisible($main) -or
        ![Test.YoursRemotelyShell]::HasIconBounds($iconOwner)) {
        throw 'Expected the receiver in the tray with a hidden dashboard.'
    }
}
function Find-Delivery {
    Find-YoursRemotelyWindow "Interaction $([char]0x00b7) Yours Remotely"
}
function Wait-GuestDelivery {
    Wait-YoursRemotelyState { (Find-Delivery) -ne [IntPtr]::Zero } 'Missing interaction.'
    $window = Find-Delivery
    Wait-YoursRemotelyState { [Test.YoursRemotelyShell]::PassiveSurface($window) } 'Effect could intercept input.'
    Assert-DashboardHidden
    foreach ($caption in 'Done', 'Dismiss', 'Accept', 'Decline') {
        if (Find-YoursRemotelyControl $caption ([System.Windows.Automation.ControlType]::Button) $window) {
            throw 'Unexpected button in an automatic passive effect.'
        }
    }
    return $window
}
function Assert-Delivery([string] $Step) {
    $message = Read-BrowserInput '^[a-f0-9]{32}$'
    $window = Wait-GuestDelivery
    $text = [System.Windows.Automation.ControlType]::Text
    Wait-YoursRemotelyState {
        $body = Find-YoursRemotelyControl $message $text $window
        $body -and !$body.Current.IsOffscreen -and $body.Current.BoundingRectangle.Width -gt 0
    } 'Missing automatic message.'
    Assert-DashboardHidden
    Confirm-Step $Step
}
function Confirm-Withdrawal([string] $Step) {
    Wait-YoursRemotelyState { (Find-Delivery) -eq [IntPtr]::Zero } 'Interaction remained after withdrawal.'
    Assert-DashboardHidden
    Confirm-Step $Step
}

$app.Refresh()
$main = $app.MainWindowHandle
Wait-YoursRemotelyState {
    [Test.YoursRemotelyShell]::FindIconOwner($main, $app.Id) -ne [IntPtr]::Zero
} 'Shell did not return this receiver icon.'
$iconOwner = [Test.YoursRemotelyShell]::FindIconOwner($main, $app.Id)
Confirm-Step 'ready'
$origin = $env:YR_TEST_DESKTOP_ORIGIN
if ($origin -cnotmatch '^http://127\.0\.0\.1:[0-9]{4,5}$') { throw 'Invalid relay.' }
if (([uri]$origin).Port -lt 1024) { throw 'Invalid relay port.' }
Set-ReceiverField 'Handle' (Read-BrowserInput '^browser_[a-f0-9]{10}$')
Set-ReceiverField 'Password' (Read-BrowserInput '^[a-f0-9]{32}$') $true
if ((Find-YoursRemotelyControl 'Messages' ([System.Windows.Automation.ControlType]::CheckBox) $main) -or
    (Find-YoursRemotelyControl 'Reactions' ([System.Windows.Automation.ControlType]::CheckBox) $main)) {
    throw 'Sign-in must not display permission choices.'
}
Invoke-YoursRemotelyButton 'Sign in' $main
Wait-YoursRemotelyState { Find-YoursRemotelyControl 'Review permissions' ([System.Windows.Automation.ControlType]::Button) $main } 'Enrollment failed.'
if (!(Get-YoursRemotelyPreference).encryptedDevice) { throw 'Device was not remembered securely.' }
Confirm-Step 'enrolled'
$null = Read-BrowserInput '^configure$'
Invoke-YoursRemotelyButton 'Review permissions' $main
Set-YoursRemotelyOption 'Message' $true
Set-YoursRemotelyOption 'Reaction' $true
Invoke-YoursRemotelyButton 'Save permissions' $main
Wait-YoursRemotelyState { (Get-YoursRemotelyPreference).permissions.Count -eq 2 } 'Missing local scope.'
Invoke-YoursRemotelyButton 'Settings' $main
Set-YoursRemotelyOption 'Remember on this PC' $false
Wait-YoursRemotelyState { !(Get-YoursRemotelyPreference).encryptedDevice } 'Device was remembered despite opting out.'
Invoke-YoursRemotelyButton 'Dashboard' $main
Confirm-Step 'permitted'

$null = Read-BrowserInput '^hide$'
if (!$app.CloseMainWindow()) { throw 'Could not close the enrolled dashboard.' }
Wait-YoursRemotelyState { ![Test.YoursRemotelyShell]::IsWindowVisible($main) } 'Dashboard still visible.'
Assert-DashboardHidden
Confirm-Step 'hidden'
$null = Read-BrowserInput '^disable$'
Invoke-YoursRemotelyTray 'Disable Open Links' 'Connected'
Confirm-Step 'links-off'
$null = Read-BrowserInput '^enable$'
Invoke-YoursRemotelyTray 'Enable Open Links' 'Connected'
Confirm-Step 'links-on'
Restore-YoursRemotelyInvitation
Wait-YoursRemotelyState {
    (Find-YoursRemotelyControl 'End visit' ([System.Windows.Automation.ControlType]::Button) $main) -and
        (Find-YoursRemotelyControl 'Send' ([System.Windows.Automation.ControlType]::Button) $main).Current.IsEnabled
} 'Expected an anonymous guest panel on tray restore.'
Confirm-Step 'guest-opened'
$null = Read-BrowserInput '^send$'
Invoke-YoursRemotelyButton 'Send' $main
Wait-YoursRemotelyState { (Find-Delivery) -ne [IntPtr]::Zero } 'Missing interaction sent by the guest panel.'
Confirm-Step 'guest-sent'
$null = Read-BrowserInput '^cancelled$'
Wait-YoursRemotelyState { (Find-Delivery) -eq [IntPtr]::Zero } 'Browser could not cancel the shared guest interaction.'
Invoke-YoursRemotelyButton 'Dashboard' $main
if (!$app.CloseMainWindow()) { throw 'Could not hide the guest dashboard.' }
Wait-YoursRemotelyState { ![Test.YoursRemotelyShell]::IsWindowVisible($main) } 'Receiver did not hide after the guest visit.'
Confirm-Step 'guest-cancelled'
Assert-Delivery 'displayed'
Confirm-Withdrawal 'revoked'
Assert-Delivery 'before-cut'
Confirm-Withdrawal 'narrowed'
$null = Read-BrowserInput '^dismiss$'
$reaction = Wait-GuestDelivery
# Passive effects carry only their content. Check the source and stop just this session in Playground.
Restore-YoursRemotelyFromTray
Wait-YoursRemotelyState { [Test.YoursRemotelyShell]::IsWindowVisible($main) } 'Dashboard did not restore.'
Invoke-YoursRemotelyButton 'Playground' $main
$summary = "Reaction $([char]0x00b7) Guest via Coffee break"
Wait-YoursRemotelyState {
    (Find-YoursRemotelyControl $summary ([System.Windows.Automation.ControlType]::Text) $main) -and
        (Test-YoursRemotelyControls $main @("Stop $summary", 'Stop all', 'Emergency stop'))
} 'Missing reaction origin or control.'
Invoke-YoursRemotelyButton "Stop $summary" $main
Wait-YoursRemotelyState { (Find-Delivery) -eq [IntPtr]::Zero } 'Reaction remained after local Stop.'
Invoke-YoursRemotelyButton 'Dashboard' $main
$app.Refresh()
if (!$app.CloseMainWindow()) { throw 'Could not hide the dashboard after stopping the reaction.' }
Wait-YoursRemotelyState { ![Test.YoursRemotelyShell]::IsWindowVisible($main) } 'Receiver did not hide.'
Confirm-Withdrawal 'dismissed'
Assert-Delivery 'before-loss'
Confirm-Withdrawal 'offline'
$null = Read-BrowserInput '^reconnected$'
Assert-DashboardHidden
if ((Find-Delivery) -ne [IntPtr]::Zero) { throw 'Interaction replayed after reconnect.' }
Confirm-Step 'no-replay'
Assert-Delivery 'after-recovery'
$null = Read-BrowserInput '^stop$'
Invoke-YoursRemotelyTray 'Emergency stop' 'Interaction active'
Confirm-Withdrawal 'stopped'

$null = Read-BrowserInput '^restore$'
Restore-YoursRemotelyFromTray
Wait-YoursRemotelyState {
    Test-YoursRemotelyControls $app.MainWindowHandle @('Resume', 'Emergency stop', 'Exit application')
} 'Restored dashboard did not show the paused state.'
Confirm-Step 'restored'
$null = Read-BrowserInput '^remember$'
Invoke-YoursRemotelyButton 'Settings' $main
Set-YoursRemotelyOption 'Remember on this PC' $true
Wait-YoursRemotelyState {
    $saved = Get-YoursRemotelyPreference
    $saved.encryptedDevice -and $saved.safety.paused -and $saved.safety.linksOff -and !$saved.safety.pendingStop
} 'Expected a protected enrollment and confirmed local Stop.'
if (Get-YoursRemotelyStartup) { throw 'Remembering a device must not enable startup.' }
Confirm-Step 'remembered'
if (!$app.CloseMainWindow()) { throw 'Could not hide the receiver for tray Exit.' }
Wait-YoursRemotelyState { ![Test.YoursRemotelyShell]::IsWindowVisible($main) } 'Dashboard remained visible before tray Exit.'
Invoke-YoursRemotelyTray 'Exit application' 'Paused'
if (!$app.WaitForExit(10000) -or $app.ExitCode -ne 0) { throw 'Tray Exit failed.' }
Wait-YoursRemotelyState { ![Test.YoursRemotelyShell]::HasIconBounds($iconOwner) } 'Tray icon remained after Exit.'
Confirm-Step 'exited'

# The account will have resumed elsewhere. Only an explicit local choice can lift the veto.
$null = Read-BrowserInput '^restart$'
$preferences = Join-Path $profileFolder 'preferences.json'
$protectedBefore = (Get-FileHash $preferences).Hash
Install-YoursRemotelyApp
if ((Get-YoursRemotelyStartup) -or (Get-FileHash $preferences).Hash -ne $protectedBefore) {
    throw 'Reinstall changed the protected profile or overrode installation opt-out.'
}
$app = Start-Process -FilePath $exe -ArgumentList '--startup' -PassThru
if (!$app.WaitForInputIdle(12000)) { throw 'Remembered sign-in did not start.' }
Start-Sleep -Milliseconds 1200
$app.Refresh()
if ($app.HasExited -or $app.MainWindowHandle -ne 0) { throw 'Remembered startup did not stay in tray.' }
Restore-YoursRemotelyWindow
Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Missing remembered dashboard.'
$main = $app.MainWindowHandle
Wait-YoursRemotelyState {
    (Test-YoursRemotelyControls $main @('Resume', 'Emergency stop', 'Exit application')) -and
        (Find-YoursRemotelyControl 'Manage Open Links' ([System.Windows.Automation.ControlType]::Button) $main)
} 'A remembered, connected receiver must retain local Stop.'
if ((Find-Delivery) -ne [IntPtr]::Zero) { throw 'Interaction replayed after relaunch.' }
Confirm-Step 'remembered-restart'

$null = Read-BrowserInput '^blocked$'
if ((Find-Delivery) -ne [IntPtr]::Zero -or
    !(Test-YoursRemotelyControls $main @('Resume', 'Emergency stop', 'Exit application'))) {
    throw 'The local veto did not survive a fresh interaction.'
}
Confirm-Step 'vetoed'

$null = Read-BrowserInput '^removed$'
Wait-YoursRemotelyState {
    $saved = Get-YoursRemotelyPreference
    $saved -and !$saved.encryptedDevice -and $saved.safety.paused -and $saved.safety.linksOff -and
        (Find-YoursRemotelyControl 'Reconnect' ([System.Windows.Automation.ControlType]::Button) $main)
} 'Revocation must remove the remembered device and keep local Stop.'
Exit-YoursRemotelyApp
$app = Start-Process -FilePath $exe -PassThru
Wait-YoursRemotelyState {
    $app.Refresh()
    $app.MainWindowHandle -ne 0 -and
        (Test-YoursRemotelyControls $app.MainWindowHandle @('Resume', 'Emergency stop', 'Exit application')) -and
        (Find-YoursRemotelyControl 'Sign in' ([System.Windows.Automation.ControlType]::Button) $app.MainWindowHandle)
} 'Expected a fresh sign-in after removal.'
Exit-YoursRemotelyApp
Confirm-Step 'forgotten'

# Follow a real shell protocol launch while the receiver is closed. Sign up inside the app.
$app = Open-YoursRemotelyProtocol
Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -ne 0 -and $app.Path -eq $exe } 'Cold protocol launch failed.'
$main = $app.MainWindowHandle
$handle = Read-BrowserInput '^browser_[a-f0-9]{10}$'
Wait-YoursRemotelyState {
    Find-YoursRemotelyControl "Invitation from @$handle. Sign in or register to review it." ([System.Windows.Automation.ControlType]::Text) $main
} 'No invitation at sign-in.'
Invoke-YoursRemotelyButton 'Create an account' $main
Wait-YoursRemotelyState { Find-YoursRemotelyControl 'Create account' ([System.Windows.Automation.ControlType]::Button) $main } 'No native registration.'
foreach ($name in 'Message', 'Reaction', 'Overlay') {
    if (Find-YoursRemotelyControl $name ([System.Windows.Automation.ControlType]::CheckBox) $main) {
        throw 'Unexpected permission prompt during registration.'
    }
}
Set-ReceiverField 'Handle' (Read-BrowserInput '^desktop_[a-f0-9]{10}$')
Set-ReceiverField 'Password' (Read-BrowserInput '^[a-f0-9]{32}$') $true
Invoke-YoursRemotelyButton 'Create account' $main
Wait-YoursRemotelyState { Find-YoursRemotelyControl 'Accept invitation' ([System.Windows.Automation.ControlType]::Button) $main } 'Invitation lost on signup.'
if ((Get-YoursRemotelyPreference).permissions.Count -ne 0) { throw 'Signup preselected permissions.' }
Confirm-Step 'friend-preview'
$null = Read-BrowserInput '^accept$'
Invoke-YoursRemotelyButton 'Accept invitation' $main
Wait-YoursRemotelyState { Find-YoursRemotelyControl "You$([char]0x2019)re now friends." ([System.Windows.Automation.ControlType]::Text) $main } 'Friend invitation failed.'
Confirm-Step 'friends'
Restore-YoursRemotelyInvitation
Wait-YoursRemotelyState { Find-YoursRemotelyControl 'Join group' ([System.Windows.Automation.ControlType]::Button) $main } 'Expected a group preview in the running app.'
Confirm-Step 'group-preview'
$null = Read-BrowserInput '^join$'
Invoke-YoursRemotelyButton 'Join group' $main
Wait-YoursRemotelyState { Find-YoursRemotelyControl 'You joined the group.' ([System.Windows.Automation.ControlType]::Text) $main } 'Group invitation failed.'
if ((Get-YoursRemotelyPreference).permissions.Count -ne 0) { throw 'An invitation conferred permissions.' }
Exit-YoursRemotelyApp
Confirm-Step 'group-joined'
