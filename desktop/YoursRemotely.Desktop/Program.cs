using System.IO.Pipes;
using Avalonia;
using Avalonia.Threading;
using YoursRemotely.Core;
using YoursRemotely.Desktop.Platform;

namespace YoursRemotely.Desktop;

internal static class Program
{
    private static readonly string Pipe = Brand.Key + ".Open.v2." +
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Environment.UserName)))[..12];
    internal static bool Startup { get; private set; }
    private static readonly object Sync = new();
    private static DesktopLaunch? _pending;
    private static Action<DesktopLaunch>? _receive;

    internal static void SetLauncher(Action<DesktopLaunch>? receive)
    {
        DesktopLaunch? pending;
        lock (Sync)
        {
            _receive = receive;
            pending = _pending;
            _pending = null;
        }
        if (pending != null) receive?.Invoke(pending);
    }

    private static void Deliver(DesktopLaunch request)
    {
        lock (Sync)
        {
            // A second process can connect before Avalonia has created the first dashboard.
            if (_receive == null)
            {
                if (_pending == null || request.Invitation) _pending = request;
                return;
            }
        }
        Dispatcher.UIThread.Post(() => _receive?.Invoke(request));
    }

    [STAThread]
    public static int Main(string[] args)
    {
        var launch = DesktopLaunch.Parse(args);
        if (launch == null) return 2;
        Startup = launch.Startup;
#if WINDOWS
        // Set PMv2 before Avalonia or the WinForms tray creates an HWND.
        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
#endif
        // Separate shell launches may live in distinct POSIX sessions on the same desktop.
        var options = new NamedWaitHandleOptions { CurrentSessionOnly = false, CurrentUserOnly = true };
        using var mutex = new Mutex(true, Brand.Key + ".Singleton.v1", options, out var first);
        if (!first)
        {
            if (Startup) return 0;
            try
            {
                using var client = new NamedPipeClientStream(".", Pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                client.Connect(1500);
                launch.Forward(client);
            }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine("The running instance could not be contacted.");
                return 2;
            }
            return 0;
        }
        using var stop = new CancellationTokenSource();
        if (launch.Invitation) _pending = launch;
        _ = Task.Run(() => ListenAsync(stop.Token));
        try
        {
            return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont()
#if WINDOWS
                .With(new Win32PlatformOptions { DpiAwareness = Win32DpiAwareness.PerMonitorDpiAware })
#endif
                .StartWithClassicDesktopLifetime([]);
        }
        finally
        {
            stop.Cancel();
            mutex.ReleaseMutex();
        }
    }

    private static async Task ListenAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(Pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(ct);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(2));
                if (await DesktopLaunch.ReadAsync(server, timeout.Token) is { } launch) Deliver(launch);
            }
            catch (OperationCanceledException) { }
            catch (IOException) { await Task.Delay(250, ct); }
        }
    }
}
