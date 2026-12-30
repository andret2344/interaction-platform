using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace YoursRemotely.Desktop.Platform;

/// <summary>Remove just our own visual surface from native pointer targeting. No input listeners.</summary>
internal static class PassiveSurface
{
    public static bool MakeClickThrough(Window surface)
    {
        if (surface.TryGetPlatformHandle() is not { Handle: not 0 } handle) return false;
        surface.IsHitTestVisible = false;
        try
        {
#if WINDOWS
            if (handle.HandleDescriptor != "HWND") return false;
            const int styleIndex = -20;
            // WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW.
            const int required = 0x80000 | 0x20 | 0x08000000 | 0x80;
            var current = GetWindowLongPtrW(handle.Handle, styleIndex);
            _ = SetWindowLongPtrW(handle.Handle, styleIndex, current | required);
            return (GetWindowLongPtrW(handle.Handle, styleIndex) & required) == required;
#else
            if (!OperatingSystem.IsLinux() || handle.HandleDescriptor != "XID") return false;
            var display = XOpenDisplay(0);
            if (display == 0) return false;
            try
            {
                if (XShapeQueryExtension(display, out _, out _) == 0 ||
                    XShapeQueryVersion(display, out var major, out var minor) == 0 ||
                    major < 1 || (major == 1 && minor < 1)) return false;
                // ShapeInput, ShapeSet, empty rectangle list. Keep the visual region intact.
                XShapeCombineRectangles(display, handle.Handle, 2, 0, 0, 0, 0, 0, 0);
                return true;
            }
            finally { _ = XCloseDisplay(display); }
#endif
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

#if WINDOWS
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SetWindowLongPtrW(nint window, int index, nint value);
#else
    [DllImport("libX11.so.6")]
    private static extern nint XOpenDisplay(nint name);
    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(nint display);
    [DllImport("libXext.so.6")]
    private static extern int XShapeQueryExtension(nint display, out int eventBase, out int errorBase);
    [DllImport("libXext.so.6")]
    private static extern int XShapeQueryVersion(nint display, out int major, out int minor);
    [DllImport("libXext.so.6")]
    private static extern void XShapeCombineRectangles(nint display, nint window, int kind, int x, int y,
        nint rectangles, int count, int operation, int ordering);
#endif
}
