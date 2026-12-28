#if WINDOWS
using System.Runtime.InteropServices;

namespace YoursRemotely.Desktop.Platform;

/// <summary>Confirm that Explorer knows this receiver's own notification icon before hiding.</summary>
internal sealed class WindowsNotificationArea
{
    // The pinned, self-contained Windows Forms runtime gives the first NotifyIcon ID 1.
    // Do not guess other IDs if that changes. The installed-package test checks this assumption.
    private const uint ReceiverIcon = 1;
    private readonly uint _thread = GetCurrentThreadId();
    private nint _owner;

    public bool Registered()
    {
        if (FindWindowW("Shell_TrayWnd", null) == 0) return false;
        if (_owner != 0 && GetWindowThreadProcessId(_owner, out var process) == _thread &&
            process == Environment.ProcessId && HasBounds(_owner)) return true;

        // WinForms owns a separate window for the icon. Search only our own UI thread.
        _owner = 0;
        EnumThreadWindows(_thread, (window, _) =>
        {
            if (!HasBounds(window)) return true;
            _owner = window;
            return false;
        }, 0);
        return _owner != 0;
    }

    private static bool HasBounds(nint window)
    {
        var icon = new IconIdentifier
        {
            Size = (uint)Marshal.SizeOf<IconIdentifier>(), Window = window, Id = ReceiverIcon
        };
        // Explorer can report the bounds of the overflow button when the icon is collapsed.
        return Shell_NotifyIconGetRect(ref icon, out var bounds) >= 0 &&
            bounds.Right > bounds.Left && bounds.Bottom > bounds.Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconIdentifier
    {
        public uint Size;
        public nint Window;
        public uint Id;
        public Guid Guid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    private delegate bool WindowCallback(nint window, nint state);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool EnumThreadWindows(uint thread, WindowCallback callback, nint state);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint FindWindowW(string className, string? windowName);

    [DllImport("shell32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int Shell_NotifyIconGetRect(ref IconIdentifier icon, out Rect bounds);
}
#endif
