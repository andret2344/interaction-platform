#if !WINDOWS
using System.Runtime.InteropServices;

namespace YoursRemotely.Desktop.Platform;

internal static class LinuxDesktop
{
    [DllImport("libdbus-1.so.3")]
    private static extern nint dbus_bus_get(int type, nint error);

    [DllImport("libdbus-1.so.3")]
    private static extern int dbus_bus_name_has_owner(nint bus, string name, nint error);

    [DllImport("libdbus-1.so.3")]
    private static extern void dbus_connection_unref(nint bus);

    [DllImport("libnotify.so.4")]
    private static extern int notify_init(string app);

    [DllImport("libnotify.so.4")]
    private static extern nint notify_notification_new(string title, string body, string? icon);

    [DllImport("libnotify.so.4")]
    private static extern int notify_notification_show(nint notification, nint error);

    [DllImport("libgobject-2.0.so.0")]
    private static extern void g_object_unref(nint instance);

    public static bool HasNotificationArea()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"))) return false;
        try
        {
            var bus = dbus_bus_get(0, 0);
            if (bus == 0) return false;
            try { return dbus_bus_name_has_owner(bus, "org.kde.StatusNotifierWatcher", 0) != 0; }
            finally { dbus_connection_unref(bus); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    public static void Notify(string title, string text)
    {
        // Only local, static copy is shown. No sender, interaction content or URL is sent to the shell.
        try
        {
            if (notify_init(Brand.Name) == 0) return;
            var notification = notify_notification_new(title, text, null);
            if (notification == 0) return;
            try { _ = notify_notification_show(notification, 0); }
            finally { g_object_unref(notification); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            Console.Error.WriteLine("Desktop notifications unavailable. Using in-app requests.");
        }
    }
}
#endif
