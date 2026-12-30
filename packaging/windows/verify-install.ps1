# Run only on a fresh Windows CI runner. Never replace a user's installation or preferences.
param([switch] $Live)
$ErrorActionPreference = 'Stop'
trap {
    if ($Live) {
        # Only the source location and the standard PowerShell category may leave the harness.
        [Console]::Out.WriteLine("failed verify-install.ps1:$($_.InvocationInfo.ScriptLineNumber)")
        [Console]::Out.WriteLine("category-$($_.CategoryInfo.Category.ToString().ToLowerInvariant())")
        [Console]::Out.Flush()
    }
    break
}
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This destructive installation test is restricted to a disposable GitHub-hosted runner.'
}
if ($Live -and ($env:YR_WINDOWS_TRAY -ne '1' -or $env:YR_TEST_ORIGIN -cne 'http://127.0.0.1:5173' -or
    ![Console]::IsInputRedirected)) {
    throw 'The live test needs the isolated service and the browser test pipe.'
}
$targets = @(Get-ChildItem (Join-Path $PSScriptRoot '..\..\artifacts') -Filter '*-setup.exe')
if ($targets.Count -ne 1) { throw 'Expected one installer.' }
$setup = $targets[0].FullName
$expected = ((Get-Content -LiteralPath "$setup.sha256" -Raw) -split ' ')[0]
$actual = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash
if ($expected -notmatch '^[0-9a-f]{64}$' -or $actual -ne $expected) {
    throw 'Installer checksum mismatch.'
}
$folder = Join-Path $env:RUNNER_TEMP ('yours-remotely-smoke-' + [guid]::NewGuid().ToString('N'))
$profileFolder = Join-Path $env:LOCALAPPDATA 'YoursRemotely'
$protocolKey = 'HKCU:\Software\Classes\yours-remotely'
function Get-YoursRemotelyStartup {
    # After opt-out the key may exist with no matching value. Windows PowerShell can throw for that case.
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Microsoft\Windows\CurrentVersion\Run')
    if ($key) {
        try { $key.GetValue('YoursRemotely', $null) } finally { $key.Dispose() }
    }
}
if ((Test-Path $profileFolder) -or (Test-Path $protocolKey) -or (Get-YoursRemotelyStartup) -or
    (Get-Process 'YoursRemotely.Desktop' -ErrorAction SilentlyContinue)) {
    throw 'Expected an empty desktop profile.'
}
function Wait-YoursRemotelyState([scriptblock] $Condition, [string] $Failure) {
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    do {
        if (& $Condition) { return }
        Start-Sleep -Milliseconds 200
    } while ($timer.Elapsed.TotalSeconds -lt 20)
    throw $Failure
}
Add-Type -Name YoursRemotelyShell -Namespace Test -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling=true)]
private static extern System.IntPtr FindWindowW(string className, string title);
// Keep null as a true Win32 wildcard. Windows PowerShell can coerce null strings to "".
public static System.IntPtr WindowByClass(string name) { return FindWindowW(name, null); }
public static System.IntPtr WindowByTitle(string title) { return FindWindowW(null, title); }
[System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling=true)]
private static extern int GetWindowLongW(System.IntPtr window, int index);
public static bool PassiveSurface(System.IntPtr window) {
    // Layered, transparent to pointer targeting, non-activating and absent from the taskbar.
    const int passive = 0x80000 | 0x20 | 0x08000000 | 0x80;
    return (GetWindowLongW(window, -20) & passive) == passive;
}
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool ShowWindowAsync(System.IntPtr window, int command);
[System.Runtime.InteropServices.DllImport("user32.dll")]
private static extern System.IntPtr GetWindowDpiAwarenessContext(System.IntPtr window);
[System.Runtime.InteropServices.DllImport("user32.dll")]
private static extern bool AreDpiAwarenessContextsEqual(System.IntPtr first, System.IntPtr second);
public static bool IsPerMonitorV2(System.IntPtr window) {
    return AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(window), new System.IntPtr(-4));
}
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool IsWindowVisible(System.IntPtr window);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool SetWindowPos(System.IntPtr window, System.IntPtr after, int x, int y, int width, int height, uint flags);
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
private struct Rect { public int Left, Top, Right, Bottom; }
[System.Runtime.InteropServices.DllImport("user32.dll")]
private static extern bool GetWindowRect(System.IntPtr window, out Rect bounds);
public static int[] WindowSize(System.IntPtr window) {
    Rect bounds;
    if (!GetWindowRect(window, out bounds)) throw new System.InvalidOperationException("Failed to read window size.");
    return new int[] { bounds.Right - bounds.Left, bounds.Bottom - bounds.Top };
}
public static int[] WindowOrigin(System.IntPtr window) {
    Rect bounds;
    if (!GetWindowRect(window, out bounds)) throw new System.InvalidOperationException("Failed to read window position.");
    return new int[] { bounds.Left, bounds.Top };
}
// UI Automation can omit notification-area overflow entirely. Ask the public shell
// API for the first WinForms NotifyIcon on the test process's own UI thread.
// No inspection of other programs, Explorer internals or simulated pointer events.
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
private struct Item {
    public uint Size;
    public System.IntPtr Window;
    public uint Id;
    public System.Guid Guid;
}
private delegate bool WindowCallback(System.IntPtr window, System.IntPtr state);
[System.Runtime.InteropServices.DllImport("user32.dll")]
private static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint pid);
public static bool OwnedBy(System.IntPtr window, int appPid) {
    uint pid;
    return GetWindowThreadProcessId(window, out pid) != 0 && pid == (uint)appPid;
}
[System.Runtime.InteropServices.DllImport("user32.dll")]
private static extern bool EnumThreadWindows(uint tid, WindowCallback callback, System.IntPtr state);
[System.Runtime.InteropServices.DllImport("shell32.dll", ExactSpelling=true)]
private static extern int Shell_NotifyIconGetRect(ref Item item, out Rect bounds);
public static bool HasIconBounds(System.IntPtr window) {
    Item item = new Item();
    item.Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Item));
    item.Window = window;
    item.Id = 1;
    Rect bounds;
    return Shell_NotifyIconGetRect(ref item, out bounds) >= 0 &&
        bounds.Right > bounds.Left && bounds.Bottom > bounds.Top;
}
// Exercise only the signed-in test process's first registered NotifyIcon. This simulates
// the callback from Explorer. It neither moves the pointer nor chooses a window by focus.
// The self-contained .NET 10 WinForms NotifyIcon uses WM_USER + 1024 and icon ID 1.
[System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling=true)]
private static extern bool PostMessageW(System.IntPtr window, uint message, System.IntPtr item, System.IntPtr data);
[System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling=true, CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
private static extern System.IntPtr FindWindowExW(System.IntPtr parent, System.IntPtr after, string cls, string title);
[System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling=true, SetLastError=true)]
private static extern bool RegisterHotKey(System.IntPtr window, int id, uint modifiers, uint key);
[System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling=true)]
private static extern bool UnregisterHotKey(System.IntPtr window, int id);
public static bool ReserveKey(int key) {
    if (RegisterHotKey(System.IntPtr.Zero, key, 0x4007, (uint)key)) return true;
    if (System.Runtime.InteropServices.Marshal.GetLastWin32Error() == 1409) return false;
    throw new System.InvalidOperationException("Hotkey test registration failed.");
}
public static void ReleaseKey(int key) {
    if (!UnregisterHotKey(System.IntPtr.Zero, key)) throw new System.InvalidOperationException("Hotkey test cleanup failed.");
}
public static bool KeyFree(int key) {
    if (!ReserveKey(key)) return false;
    ReleaseKey(key);
    return true;
}
// Send only the documented WM_HOTKEY callback to the test app's own message-only window.
public static bool NotifyShortcut(int appPid, int key) {
    var window = FindWindowExW(new System.IntPtr(-3), System.IntPtr.Zero, null, "Yours Remotely Emergency");
    return window != System.IntPtr.Zero && OwnedBy(window, appPid) &&
        PostMessageW(window, 0x0312, new System.IntPtr(0x4950 + key), new System.IntPtr((key << 16) | 7));
}
public static bool NotifyReceiver(System.IntPtr window, int appPid, bool menu) {
    if (window == System.IntPtr.Zero || !OwnedBy(window, appPid) || !HasIconBounds(window)) return false;
    System.IntPtr item = new System.IntPtr(1);
    // WM_RBUTTONUP opens the context menu. WM_LBUTTONDBLCLK followed by WM_LBUTTONUP restores.
    if (menu) return PostMessageW(window, 0x0800, item, new System.IntPtr(0x0205));
    return PostMessageW(window, 0x0800, item, new System.IntPtr(0x0203)) &&
           PostMessageW(window, 0x0800, item, new System.IntPtr(0x0202));
}
// Simulate the shell losing the tested receiver's icon without restarting Explorer.
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential,
    CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
private struct Notification {
    public uint Size;
    public System.IntPtr Window;
    public uint Id, Flags, Callback;
    public System.IntPtr Icon;
    [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst=128)]
    public string Tip;
    public uint State, StateMask;
    [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst=256)]
    public string Info;
    public uint Version;
    [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst=64)]
    public string Title;
    public uint InfoFlags;
    public System.Guid Guid;
    public System.IntPtr Balloon;
}
[System.Runtime.InteropServices.DllImport("shell32.dll", ExactSpelling=true)]
private static extern bool Shell_NotifyIconW(uint action, ref Notification icon);
public static bool DropTestRegistration(System.IntPtr window, int appPid) {
    if (window == System.IntPtr.Zero || !OwnedBy(window, appPid) || !HasIconBounds(window)) return false;
    Notification icon = new Notification();
    icon.Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Notification));
    icon.Window = window;
    icon.Id = 1;
    return Shell_NotifyIconW(2, ref icon); // NIM_DELETE
}
public static System.IntPtr FindIconOwner(System.IntPtr dashboard, int appPid) {
    uint pid;
    uint thread = GetWindowThreadProcessId(dashboard, out pid);
    if (thread == 0 || pid != (uint)appPid) throw new System.InvalidOperationException("Unexpected dashboard process.");
    System.IntPtr found = System.IntPtr.Zero;
    EnumThreadWindows(thread, delegate(System.IntPtr window, System.IntPtr state) {
        if (!HasIconBounds(window)) return true;
        found = window;
        return false;
    }, System.IntPtr.Zero);
    return found;
}
'@
$exe = Join-Path $folder 'YoursRemotely.Desktop.exe'
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Yours Remotely\Yours Remotely.lnk'
$startupCommand = '"' + $exe + '" --startup'
function Assert-YoursRemotelyProtocol {
    $handler = (Get-Item "$protocolKey\shell\open\command").GetValue('')
    $icon = (Get-Item "$protocolKey\DefaultIcon").GetValue('')
    if ($handler -ne ('"' + $exe + '" --invite "%1"') -or $icon -ne ('"' + $exe + '",0') -or
        $null -eq (Get-Item $protocolKey).GetValue('URL Protocol')) {
        throw 'Missing or unsafe per-user protocol registration.'
    }
}
function Install-YoursRemotelyApp([switch] $OptOut) {
    $options = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', '/LANG=english', ('/DIR="' + $folder + '"'))
    if ($OptOut) { $options += '/MERGETASKS="!startup"' }
    $install = Start-Process -FilePath $setup -Wait -PassThru -ArgumentList $options
    if ($install.ExitCode -ne 0 -or !(Test-Path $exe) -or !(Test-Path $menu)) { throw 'Setup or shortcut creation failed.' }
    Assert-YoursRemotelyProtocol
    $version = ([xml](Get-Content (Join-Path $PSScriptRoot '..\..\desktop\YoursRemotely.Desktop\YoursRemotely.Desktop.csproj') -Raw)).Project.PropertyGroup.Version
    foreach ($artifact in $exe, $setup) {
        $info = (Get-Item $artifact).VersionInfo
        if ($info.ProductName.TrimEnd() -cne 'Yours Remotely') {
            throw "Wrong product name on $([IO.Path]::GetFileName($artifact))."
        }
        $numeric = ($info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart) -join '.'
        # Inno Setup pads the fixed-width text resource with spaces. Verify both values independently.
        if ($numeric -ne "$version.0" -or $info.FileVersion.TrimEnd() -ne "$version.0") {
            throw "Unexpected version of $([IO.Path]::GetFileName($artifact)). Expected $version.0, found $numeric ($($info.FileVersion))."
        }
    }
}
$app = $null
try {
    Install-YoursRemotelyApp -OptOut:$Live
    if ($Live) {
        if (Get-YoursRemotelyStartup) { throw 'Setup ignored the startup opt-out.' }
    } elseif ((Get-YoursRemotelyStartup) -ne $startupCommand) { throw 'Default tray startup is missing.' }
    $app = Start-Process -FilePath $exe -PassThru
    Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Dashboard did not appear.'
    function Restore-YoursRemotelyWindow {
        $second = Start-Process -FilePath $exe -PassThru
        if (!$second.WaitForExit(7000) -or $second.ExitCode -ne 0) { throw 'Second instance did not hand off.' }
        Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Second launch did not restore the first window.'
    }
    function Restore-YoursRemotelyFromTray {
        if ($app.HasExited -or $app.Path -ne $exe -or
            ![Test.YoursRemotelyShell]::NotifyReceiver($iconOwner, $app.Id, $false)) {
            throw 'Cannot verify double-click callback for this receiver.'
        }
        Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Double-click callback did not restore the dashboard.'
    }
    $hasTray = [Test.YoursRemotelyShell]::WindowByClass('Shell_TrayWnd') -ne [IntPtr]::Zero
    $iconOwner = [IntPtr]::Zero
    if ($hasTray) {
        Wait-YoursRemotelyState {
            [Test.YoursRemotelyShell]::FindIconOwner($app.MainWindowHandle, $app.Id) -ne [IntPtr]::Zero
        } 'Explorer did not confirm the receiver registration.'
        $iconOwner = [Test.YoursRemotelyShell]::FindIconOwner($app.MainWindowHandle, $app.Id)
    }
    if ($Live) {
        if (!$hasTray) { throw 'The live scenario requires Explorer.' }
    } elseif (!$app.CloseMainWindow()) {
        throw 'Could not close the dashboard.'
    } elseif ($hasTray) {
        Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -eq 0 } 'Close did not hide the dashboard.'
        if ($app.HasExited) { throw 'Default close terminated the application.' }
        Wait-YoursRemotelyState { [Test.YoursRemotelyShell]::HasIconBounds($iconOwner) } 'Tray item missing after close.'
        Write-Output 'Shell returned a notification icon rectangle for this receiver after close.'
        Restore-YoursRemotelyWindow
        if (![Test.YoursRemotelyShell]::ShowWindowAsync($app.MainWindowHandle, 6)) { throw 'Minimize request failed.' }
        Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -eq 0 } 'Minimize did not hide the dashboard.'
        if ($app.HasExited) { throw 'Minimize terminated the application.' }
        Wait-YoursRemotelyState { [Test.YoursRemotelyShell]::HasIconBounds($iconOwner) } 'Tray item missing after minimize.'
        Write-Output 'Shell still returned the receiver icon rectangle after minimize.'
        Restore-YoursRemotelyFromTray
        Write-Output 'Restored after close by second launch and after minimize by the simulated double-click callback.'
    } else {
        if (!$app.WaitForExit(10000) -or $app.ExitCode -ne 0) { throw 'Missing shell must prevent hidden operation.' }
        $app = Start-Process -FilePath $exe -PassThru
        Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Relaunch did not show the dashboard.'
        Restore-YoursRemotelyWindow
        Write-Output 'No shell. Verified safe close and visible relaunch. Tray hiding still needs an Explorer session.'
    }

    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    function Find-YoursRemotelyControl([string] $Label, [System.Windows.Automation.ControlType] $Type,
                                     [IntPtr] $Window = [IntPtr]::Zero) {
        $app.Refresh()
        if ($app.HasExited) { return }
        if ($Window -eq [IntPtr]::Zero) { $Window = $app.MainWindowHandle }
        if ($Window -eq [IntPtr]::Zero) { return }
        if (![Test.YoursRemotelyShell]::OwnedBy($Window, $app.Id)) { return }
        try {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle($Window)
            if ($root.Current.ProcessId -ne $app.Id) { return }
        } catch [System.Windows.Automation.ElementNotAvailableException] { return }
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Label),
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, $Type))
        $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    }
    function Invoke-YoursRemotelyButton([string] $Label, [IntPtr] $Window = [IntPtr]::Zero) {
        $type = [System.Windows.Automation.ControlType]::Button
        Wait-YoursRemotelyState { Find-YoursRemotelyControl $Label $type $Window } "Missing button $Label"
        $button = Find-YoursRemotelyControl $Label $type $Window
        $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    }
    function Find-YoursRemotelyMenuItem([string] $Label) {
        if ($app.HasExited -or $app.Path -ne $exe) { throw 'Test receiver unavailable.' }
        $owner = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id)
        $windows = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
            [System.Windows.Automation.TreeScope]::Children, $owner)
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Label),
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::MenuItem))
        foreach ($candidate in $windows) {
            try {
                $item = $candidate.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
                if ($item -and $item.Current.ProcessId -eq $app.Id -and !$item.Current.IsOffscreen -and
                    $item.Current.BoundingRectangle.Width -gt 0 -and $item.Current.BoundingRectangle.Height -gt 0) {
                    return $item
                }
            } catch [System.Windows.Automation.ElementNotAvailableException] { continue }
        }
    }
    function Invoke-YoursRemotelyTray([string] $Label, [string] $Status) {
        if ($app.HasExited -or $app.Path -ne $exe -or
            ![Test.YoursRemotelyShell]::NotifyReceiver($iconOwner, $app.Id, $true)) {
            throw 'Cannot open the registered receiver menu.'
        }
        Wait-YoursRemotelyState { Find-YoursRemotelyMenuItem $Label } "Tray action missing: $Label"
        if ($Status) {
            Wait-YoursRemotelyState { Find-YoursRemotelyMenuItem $Status } "Missing menu status: $Status"
            if ((Find-YoursRemotelyMenuItem $Status).Current.IsEnabled) { throw 'Menu status must be read only.' }
        }
        Wait-YoursRemotelyState {
            $candidate = Find-YoursRemotelyMenuItem $Label
            $candidate -and $candidate.Current.IsEnabled
        } "Tray action remained unavailable: $Label"
        $item = Find-YoursRemotelyMenuItem $Label
        if (!$item -or !$item.Current.IsEnabled) { throw "Tray action unavailable: $Label" }
        $item.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        if ($Label -ne 'Exit application') {
            Wait-YoursRemotelyState { !(Find-YoursRemotelyMenuItem 'Open application') } 'Tray menu remained open after action.'
        }
    }
    function Find-YoursRemotelyWindow([string] $Name) {
        $match = [Test.YoursRemotelyShell]::WindowByTitle($name)
        # A Win32 window may already be visible while its UI Automation peer is
        # still being created or removed. Identify the owner via the HWND here.
        if ($match -ne [IntPtr]::Zero -and [Test.YoursRemotelyShell]::IsWindowVisible($match) -and
            [Test.YoursRemotelyShell]::OwnedBy($match, $app.Id)) {
            return $match
        }
        $app.Refresh()
        if ($app.HasExited) { throw 'Receiver exited during window verification.' }
        $owner = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id)
        $windows = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
            [System.Windows.Automation.TreeScope]::Children, $owner)
        foreach ($candidate in $windows) {
            try {
                if ($candidate.Current.Name -eq $name) {
                    $handle = [IntPtr]$candidate.Current.NativeWindowHandle
                    if ([Test.YoursRemotelyShell]::IsWindowVisible($handle) -and
                        [Test.YoursRemotelyShell]::OwnedBy($handle, $app.Id)) { return $handle }
                }
            } catch [System.Windows.Automation.ElementNotAvailableException] { continue }
        }
        return [IntPtr]::Zero
    }
    function Find-YoursRemotelyPreview {
        $dot = [char]0x00b7
        Find-YoursRemotelyWindow "Preview $dot Message $dot Yours Remotely"
    }
    function Test-YoursRemotelyIcon {
        # Ask only for this product's public offline status. Explorer can hide overflow items from UIA.
        $status = "Yours Remotely $([char]0x00b7) Offline"
        $condition = [System.Windows.Automation.OrCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $status),
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::HelpTextProperty, $status))
        foreach ($class in 'Shell_TrayWnd', 'NotifyIconOverflowWindow', 'TopLevelWindowForOverflowXamlIsland') {
            $handle = [Test.YoursRemotelyShell]::WindowByClass($class)
            if ($handle -eq [IntPtr]::Zero) { continue }
            try {
                $shell = [System.Windows.Automation.AutomationElement]::FromHandle($handle)
                if ($shell.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)) { return $true }
            } catch [System.Windows.Automation.ElementNotAvailableException] {
                # An overflow window closed during the query.
                continue
            }
        }
        return $false
    }
    function Open-YoursRemotelyOverflow {
        # Only the standard overflow control on the disposable runner. No synthetic desktop input.
        $handle = [Test.YoursRemotelyShell]::WindowByClass('Shell_TrayWnd')
        if ($handle -eq [IntPtr]::Zero) { return $false }
        $shell = [System.Windows.Automation.AutomationElement]::FromHandle($handle)
        foreach ($name in 'Show hidden icons', 'Hidden icons', 'System tray overflow') {
            $condition = [System.Windows.Automation.AndCondition]::new(
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $name),
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                    [System.Windows.Automation.ControlType]::Button))
            $control = $shell.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
            if (!$control -or !$control.Current.IsEnabled -or $control.Current.IsOffscreen) { continue }
            $pattern = $null
            if ($control.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) {
                $pattern.Invoke()
            } elseif ($control.TryGetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$pattern)) {
                $pattern.Expand()
            } else {
                continue
            }
            Start-Sleep -Milliseconds 600
            return $true
        }
        return $false
    }
    function Test-YoursRemotelyControls([IntPtr] $Window, [string[]] $Labels) {
        $bounds = [System.Windows.Automation.AutomationElement]::FromHandle($Window).Current.BoundingRectangle
        foreach ($label in $Labels) {
            $control = Find-YoursRemotelyControl $label ([System.Windows.Automation.ControlType]::Button) $Window
            if (!$control -or $control.Current.IsOffscreen -or !$control.Current.IsEnabled) { return $false }
            $rect = $control.Current.BoundingRectangle
            if ($rect.Width -lt 1 -or $rect.Height -lt 1 -or !$bounds.Contains($rect)) { return $false }
        }
        return $true
    }
    function Set-YoursRemotelySize([IntPtr] $Window, [int] $Width, [int] $Height) {
        # SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE
        if (![Test.YoursRemotelyShell]::SetWindowPos($Window, [IntPtr]::Zero, 0, 0, $Width, $Height, 0x16)) {
            throw 'Could not resize dashboard.'
        }
    }
    function Set-YoursRemotelyOption([string] $Label, [bool] $Enabled) {
        $type = [System.Windows.Automation.ControlType]::CheckBox
        Wait-YoursRemotelyState { Find-YoursRemotelyControl $Label $type } "Missing setting $Label"
        $toggle = (Find-YoursRemotelyControl $Label $type).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        $wanted = if ($Enabled) { 'On' } else { 'Off' }
        if ($toggle.Current.ToggleState.ToString() -eq $wanted) { throw "Unexpected initial state for $Label" }
        $toggle.Toggle()
        Wait-YoursRemotelyState { $toggle.Current.ToggleState.ToString() -eq $wanted } "Setting failed to change $Label"
    }
    function Exit-YoursRemotelyApp {
        Invoke-YoursRemotelyButton 'Exit application'
        if (!$app.WaitForExit(10000) -or $app.ExitCode -ne 0) { throw 'Explicit Exit failed.' }
    }
    function Get-YoursRemotelyPreference {
        $path = Join-Path $profileFolder 'preferences.json'
        if (![IO.File]::Exists($path)) { return }
        # The receiver atomically replaces this file. A polling reader must allow renames.
        $sharing = [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete
        $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, $sharing)
        try {
            $reader = [IO.StreamReader]::new($stream)
            try { $json = $reader.ReadToEnd() } finally { $reader.Dispose() }
        } finally { $stream.Dispose() }
        $json | ConvertFrom-Json
    }

    if ($Live) {
        # Keep the current process in this scope so finally also owns a relaunched receiver.
        . (Join-Path $PSScriptRoot 'qa\guest-delivery.ps1')
        return
    }

    # Keep safety and exit controls in bounds at a compact window size.
    $app.Refresh()
    $main = $app.MainWindowHandle
    if (![Test.YoursRemotelyShell]::IsPerMonitorV2($main)) { throw 'Expected Per-Monitor V2 DPI awareness.' }
    $dashboard = [System.Windows.Automation.AutomationElement]::FromHandle($main)
    # SetWindowPos sizes the full Win32 window. UI Automation may report just its client area.
    $original = [Test.YoursRemotelyShell]::WindowSize($main)
    Set-YoursRemotelySize $main 616 364
    Wait-YoursRemotelyState {
        $dashboard.Current.BoundingRectangle.Width -le 640 -and $dashboard.Current.BoundingRectangle.Height -le 400 -and
            (Test-YoursRemotelyControls $main @('Emergency stop', 'Pause', 'Exit application'))
    } 'Compact dashboard hid a safety control or Exit.'
    Invoke-YoursRemotelyButton 'Emergency stop' $main
    Wait-YoursRemotelyState { (Get-YoursRemotelyPreference).safety.paused } 'Offline Stop was not persisted.'
    Invoke-YoursRemotelyButton 'Resume'
    Wait-YoursRemotelyState { (Get-YoursRemotelyPreference).safety.paused -eq $false } 'Offline resume was not persisted.'
    Set-YoursRemotelySize $main $original[0] $original[1]
    Wait-YoursRemotelyState {
        $size = [Test.YoursRemotelyShell]::WindowSize($main)
        $size[0] -eq $original[0] -and $size[1] -eq $original[1] -and
            (Test-YoursRemotelyControls $main @('Emergency stop', 'Pause', 'Exit application'))
    } 'Could not restore dashboard size and controls.'

    Write-Output 'Compact safety controls, offline Stop, resume and size restoration passed.'

    if ($hasTray) {
        if (!$app.CloseMainWindow()) { throw 'Could not hide the dashboard for the menu test.' }
        Wait-YoursRemotelyState { ![Test.YoursRemotelyShell]::IsWindowVisible($main) } 'Dashboard still visible before menu check.'
        Invoke-YoursRemotelyTray 'Pause interactions' 'Offline'
        Wait-YoursRemotelyState { (Get-YoursRemotelyPreference).safety.paused } 'Tray Pause was not saved.'
        Invoke-YoursRemotelyTray 'Resume interactions' 'Offline'
        Wait-YoursRemotelyState { (Get-YoursRemotelyPreference).safety.paused -eq $false } 'Tray Resume was not saved.'
        Invoke-YoursRemotelyTray 'Settings' 'Offline'
        Wait-YoursRemotelyState {
            Find-YoursRemotelyControl 'Close to the tray instead of exiting' ([System.Windows.Automation.ControlType]::CheckBox) $main
        } 'Tray Settings did not open settings.'
        $app.Refresh()
        if (!$app.CloseMainWindow()) { throw 'Could not hide settings after menu check.' }
        Wait-YoursRemotelyState { ![Test.YoursRemotelyShell]::IsWindowVisible($main) } 'Settings still visible.'
        Invoke-YoursRemotelyTray 'Open application' 'Offline'
        Wait-YoursRemotelyState { [Test.YoursRemotelyShell]::IsWindowVisible($main) } 'Tray Open did not restore the window.'
        Write-Output 'Invoked the installed receiver menu via a simulated shell callback. Offline status, Pause, Resume, Settings and Open passed.'
    }

    # All cancellation controls must work while the service is unreachable, without effect chrome.
    Invoke-YoursRemotelyButton 'Playground'
    foreach ($action in 'Stop Message', 'Stop all', 'Emergency stop') {
        Invoke-YoursRemotelyButton 'Run preview' $main
        Wait-YoursRemotelyState {
            if ((Get-YoursRemotelyPreference).safety.paused) { throw 'Playground was still paused.' }
            (Find-YoursRemotelyPreview) -ne [IntPtr]::Zero
        } "Missing local Message window for $action."
        $preview = Find-YoursRemotelyPreview
        if (![Test.YoursRemotelyShell]::IsPerMonitorV2($preview)) { throw 'Preview lacks Per-Monitor V2 DPI awareness.' }
        Wait-YoursRemotelyState { [Test.YoursRemotelyShell]::PassiveSurface($preview) } 'Preview could intercept input.'
        Wait-YoursRemotelyState {
            Test-YoursRemotelyControls $main @('Stop Message', 'Stop all', 'Emergency stop')
        } 'Missing Playground safety controls.'
        if (Find-YoursRemotelyControl 'Dismiss' ([System.Windows.Automation.ControlType]::Button) $preview) {
            throw 'Unexpected button inside a passive message.'
        }
        Invoke-YoursRemotelyButton $action $main
        Wait-YoursRemotelyState { (Find-YoursRemotelyPreview) -eq [IntPtr]::Zero } 'Preview stayed open after cancellation.'
        if ($app.HasExited) { throw 'Dismissing a preview closed the receiver.' }
        Write-Output "Closed an active Message preview with $action."
        Wait-YoursRemotelyState {
            (Get-YoursRemotelyPreference).safety.paused -eq ($action -eq 'Emergency stop')
        } 'Preview cancellation left the wrong safety state.'
    }
    Wait-YoursRemotelyState { Test-YoursRemotelyControls $main @('Resume', 'Emergency stop') } 'Resume controls unavailable after preview Stop.'
    Invoke-YoursRemotelyButton 'Resume' $main
    Wait-YoursRemotelyState { Test-YoursRemotelyControls $main @('Pause', 'Emergency stop') } 'UI did not resume after preview Stop.'
    Wait-YoursRemotelyState { (Get-YoursRemotelyPreference).safety.paused -eq $false } 'Resume after preview Stop was not persisted.'
    Write-Output 'Offline Message, individual stop, Stop all and Emergency stop passed.'

    Invoke-YoursRemotelyButton 'Settings'
    if ((Get-YoursRemotelyPreference).stopShortcut -ne 'off' -or ![Test.YoursRemotelyShell]::KeyFree(0x77)) {
        throw 'Expected no default emergency shortcut.'
    }
    Invoke-YoursRemotelyButton 'Ctrl+Alt+Shift+F8'
    Wait-YoursRemotelyState {
        (Get-YoursRemotelyPreference).stopShortcut -eq 'F8' -and ![Test.YoursRemotelyShell]::KeyFree(0x77)
    } 'Could not register the selected emergency shortcut.'
    if (![Test.YoursRemotelyShell]::ReserveKey(0x78)) { throw 'Expected F9 combination to be available.' }
    try {
        Invoke-YoursRemotelyButton 'Ctrl+Alt+Shift+F9'
        Wait-YoursRemotelyState {
            Find-YoursRemotelyControl 'That emergency shortcut is unavailable. Choose a different one in Settings.' ([System.Windows.Automation.ControlType]::Text) $main
        } 'A conflicting shortcut did not report its status.'
        if ((Get-YoursRemotelyPreference).stopShortcut -ne 'F8' -or [Test.YoursRemotelyShell]::KeyFree(0x77)) {
            throw 'The old binding was lost after a conflict.'
        }
    } finally { [Test.YoursRemotelyShell]::ReleaseKey(0x78) }
    Invoke-YoursRemotelyButton 'Playground'
    Invoke-YoursRemotelyButton 'Run preview' $main
    Wait-YoursRemotelyState { (Find-YoursRemotelyPreview) -ne [IntPtr]::Zero } 'Shortcut preview not found.'
    if ($app.HasExited -or $app.Path -ne $exe -or ![Test.YoursRemotelyShell]::NotifyShortcut($app.Id, 0x77)) {
        throw 'Could not signal this receiver shortcut.'
    }
    Wait-YoursRemotelyState {
        (Find-YoursRemotelyPreview) -eq [IntPtr]::Zero -and (Get-YoursRemotelyPreference).safety.paused
    } 'Shortcut did not close the active preview and persist Stop.'
    Invoke-YoursRemotelyButton 'Resume' $main
    Invoke-YoursRemotelyButton 'Settings'
    Invoke-YoursRemotelyButton 'Ctrl+Alt+Shift+F9'
    Wait-YoursRemotelyState {
        (Get-YoursRemotelyPreference).stopShortcut -eq 'F9' -and [Test.YoursRemotelyShell]::KeyFree(0x77) -and ![Test.YoursRemotelyShell]::KeyFree(0x78)
    } 'Shortcut change did not release the previous binding.'
    Invoke-YoursRemotelyButton 'Off'
    Wait-YoursRemotelyState {
        (Get-YoursRemotelyPreference).stopShortcut -eq 'off' -and [Test.YoursRemotelyShell]::KeyFree(0x78)
    } 'The disabled shortcut remained registered.'
    Write-Output 'Shortcut registration, collision, simulated hotkey callback, Emergency stop and release passed.'
    Invoke-YoursRemotelyButton 'Dashboard'

    # Reproduce contention in the disposable test profile. Stop is local first,
    # even if a reader temporarily prevents the settings file from being replaced.
    $preferences = Join-Path $profileFolder 'preferences.json'
    $locked = [IO.File]::Open($preferences, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    try {
        Invoke-YoursRemotelyButton 'Emergency stop' $main
        Wait-YoursRemotelyState { Test-YoursRemotelyControls $main @('Resume', 'Emergency stop') } 'A blocked save prevented local Stop.'
        Wait-YoursRemotelyState { [IO.File]::Exists("$preferences.new") } 'Expected an uncommitted settings change.'
        if ((Get-YoursRemotelyPreference).safety.paused) { throw 'Expected the original file while locked.' }
    } finally { $locked.Dispose() }
    Wait-YoursRemotelyState {
        $settings = Get-YoursRemotelyPreference
        $settings.safety.paused -and $settings.safety.linksOff -and ![IO.File]::Exists("$preferences.new")
    } 'The receiver did not persist Stop after the reader released the file.'
    Invoke-YoursRemotelyButton 'Resume' $main
    Wait-YoursRemotelyState { (Get-YoursRemotelyPreference).safety.paused -eq $false } 'Could not resume after the storage test.'
    Write-Output 'Local Stop, storage contention and automatic persistence retry passed.'
    Invoke-YoursRemotelyButton 'Settings'
    $startup = 'Launch when I sign in to Windows'
    Set-YoursRemotelyOption $startup $false
    Wait-YoursRemotelyState { !(Get-YoursRemotelyStartup) } 'Default startup remained after turning off the setting.'
    Set-YoursRemotelyOption $startup $true
    Wait-YoursRemotelyState { (Get-YoursRemotelyStartup) -eq $startupCommand } 'Incorrect per-user startup target.'
    Set-YoursRemotelyOption $startup $false
    Wait-YoursRemotelyState { !(Get-YoursRemotelyStartup) } 'Startup remained enabled after opt-out.'
    Write-Output 'Offline Stop, resume, startup default, re-enable and opt-out passed.'
    if ($hasTray) {
        if (!$app.CloseMainWindow()) { throw 'Could not hide dashboard before testing loss of registration.' }
        Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -eq 0 } 'Dashboard still open before registration test.'
        if ($app.HasExited -or ![Test.YoursRemotelyShell]::DropTestRegistration($iconOwner, $app.Id)) {
            throw 'Could not simulate the missing receiver icon.'
        }
        Wait-YoursRemotelyState {
            $app.Refresh()
            $app.MainWindowHandle -ne 0 -and (Test-YoursRemotelyControls $app.MainWindowHandle @('Pause', 'Emergency stop', 'Exit application'))
        } 'Lost icon left the receiver hidden or missing safety controls.'
        Wait-YoursRemotelyState {
            [Test.YoursRemotelyShell]::FindIconOwner($app.MainWindowHandle, $app.Id) -ne [IntPtr]::Zero
        } 'The receiver did not restore its icon.'
        $iconOwner = [Test.YoursRemotelyShell]::FindIconOwner($app.MainWindowHandle, $app.Id)
        Write-Output 'Recovered the visible dashboard, safety controls and icon after loss of registration.'
        $minimized = 'Start minimized when opened manually'
        $closing = 'Close to the tray instead of exiting'
        Set-YoursRemotelyOption $minimized $true
        Wait-YoursRemotelyState { (Get-YoursRemotelyPreference).startMinimized } 'Start minimized preference not saved.'
        # A non-default client size and position must survive Exit, restart to tray and restore.
        if (![Test.YoursRemotelyShell]::SetWindowPos($main, [IntPtr]::Zero, 51, 35, 864, 488, 0x14)) {
            throw 'Cannot prepare restored window bounds.'
        }
        Wait-YoursRemotelyState {
            $size = [Test.YoursRemotelyShell]::WindowSize($main)
            $size[0] -eq 864 -and $size[1] -eq 488 -and (Test-YoursRemotelyControls $main @('Emergency stop','Exit application'))
        } 'Compact window could not be positioned.'
        Exit-YoursRemotelyApp
        if ($iconOwner -ne [IntPtr]::Zero) {
            Wait-YoursRemotelyState { ![Test.YoursRemotelyShell]::HasIconBounds($iconOwner) } 'Tray item remained after Exit.'
            Write-Output 'Shell no longer returned the receiver icon rectangle after Exit.'
        }
        $app = Start-Process -FilePath $exe -PassThru
        if (!$app.WaitForInputIdle(12000)) { throw 'The packaged receiver did not start.' }
        Start-Sleep -Milliseconds 1200
        $app.Refresh()
        if ($app.HasExited -or $app.MainWindowHandle -ne 0) { throw 'Start minimized did not hide the main window.' }
        $iconExposed = Test-YoursRemotelyIcon
        $openedOverflow = $false
        if (!$iconExposed) {
            $openedOverflow = Open-YoursRemotelyOverflow
            if ($openedOverflow) {
                Write-Output 'Invoked the standard Explorer overflow button on the runner.'
                $iconExposed = Test-YoursRemotelyIcon
            }
        }
        if ($iconExposed) {
            Write-Output 'Explorer exposed the offline notification area item through UI Automation.'
        } else {
            Write-Output 'Notification area item unavailable through UI Automation. Verify visibility and overflow by hand.'
        }
        Restore-YoursRemotelyWindow
        Wait-YoursRemotelyState {
            $size = [Test.YoursRemotelyShell]::WindowSize($app.MainWindowHandle)
            $origin = [Test.YoursRemotelyShell]::WindowOrigin($app.MainWindowHandle)
            [Math]::Abs($size[0] - 864) -le 2 -and [Math]::Abs($size[1] - 488) -le 2 -and
                [Math]::Abs($origin[0] - 51) -le 3 -and [Math]::Abs($origin[1] - 35) -le 3
        } 'Window size or position was lost after restart to tray.'
        Set-YoursRemotelySize $app.MainWindowHandle $original[0] $original[1]
        Invoke-YoursRemotelyButton 'Settings'
        Set-YoursRemotelyOption $minimized $false
        Set-YoursRemotelyOption $closing $false
        Wait-YoursRemotelyState {
            $settings = Get-YoursRemotelyPreference
            $settings -and !$settings.startMinimized -and !$settings.closeToTray
        } 'Close behavior was not saved.'
        if (!$app.CloseMainWindow() -or !$app.WaitForExit(10000) -or $app.ExitCode -ne 0) { throw 'Close-to-exit failed.' }
        if ($iconExposed) {
            if (!$openedOverflow -or (Open-YoursRemotelyOverflow)) {
                Wait-YoursRemotelyState { !(Test-YoursRemotelyIcon) } 'Notification area item remained after close-to-exit.'
                Write-Output 'Explorer no longer exposed the offline item after close-to-exit.'
            } else {
                Write-Output 'The overflow button was unavailable after exit. Verify removal by hand.'
            }
        }
        $app = Start-Process -FilePath $exe -PassThru
        Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Dashboard did not return after disabling start minimized.'
        Write-Output 'Start minimized, restoration, close-to-exit and normal relaunch passed.'
    }
    Exit-YoursRemotelyApp
    if (Get-YoursRemotelyStartup) { throw 'Startup opt-out did not persist.' }
    $savedBefore = (Get-FileHash $preferences).Hash
    Install-YoursRemotelyApp
    if ((Get-YoursRemotelyStartup) -or (Get-FileHash $preferences).Hash -ne $savedBefore) {
        throw 'Reinstallation changed settings or re-enabled startup.'
    }
    $app = Start-Process -FilePath $exe -PassThru
    Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Reinstalled application not visible.'
    Invoke-YoursRemotelyButton 'Settings'
    Set-YoursRemotelyOption $startup $true
    Wait-YoursRemotelyState { (Get-YoursRemotelyStartup) -eq $startupCommand } 'Could not restore startup.'
    Exit-YoursRemotelyApp
    Install-YoursRemotelyApp
    if ((Get-YoursRemotelyStartup) -ne $startupCommand) { throw 'Reinstallation disabled startup.' }
    $app = Start-Process -FilePath $exe -ArgumentList '--startup' -PassThru
    if (!$app.WaitForInputIdle(12000)) { throw 'Failed to launch at sign-in.' }
    if ($hasTray) {
        Start-Sleep -Milliseconds 1200
        $app.Refresh()
        if ($app.HasExited -or $app.MainWindowHandle -ne 0) { throw 'Expected default startup in the tray.' }
        Restore-YoursRemotelyWindow
    } else {
        Wait-YoursRemotelyState { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'Startup without Explorer must show the window.'
    }
    Exit-YoursRemotelyApp
    Write-Output 'Reinstall preserved both startup choices and settings. Startup launch and restore passed.'
} catch {
    if ($Live) {
        # Report only source locations. UI Automation errors may include form contents.
        $source = [IO.Path]::GetFileName($_.InvocationInfo.ScriptName)
        if ($source -in 'guest-delivery.ps1', 'verify-install.ps1') {
            [Console]::Out.WriteLine("failed $($source):$($_.InvocationInfo.ScriptLineNumber)")
        }
        foreach ($entry in ($_.ScriptStackTrace -split "`n")) {
            if ($entry -match '(guest-delivery|verify-install)\.ps1: line ([0-9]+)') {
                [Console]::Out.WriteLine("failed $($Matches[1]).ps1:$($Matches[2])")
            }
        }
        [Console]::Out.Flush()
    }
    throw
} finally {
    if ($app -and !$app.HasExited) { $app.Kill(); $app.WaitForExit() }
    $uninstaller = Join-Path $folder 'unins000.exe'
    if (Test-Path $uninstaller) {
        $remove = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru -Wait
        if ($remove.ExitCode -ne 0) { throw 'Uninstall failed.' }
    }
    if ((Test-Path $exe) -or (Test-Path $menu) -or (Test-Path $protocolKey) -or
        (Test-Path (Join-Path $profileFolder 'preferences.json')) -or (Get-YoursRemotelyStartup)) {
        throw 'Installation, protocol, startup or preferences remained after uninstall.'
    }
}
Write-Output 'Setup, launch, close policy, single-instance enforcement, explicit Exit and uninstall passed.'
