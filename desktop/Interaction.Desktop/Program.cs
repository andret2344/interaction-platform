using System.IO.Pipes;
using Avalonia;
using Avalonia.Threading;
using Interaction.Desktop.Platform;

namespace Interaction.Desktop;

internal static class Program
{
    private static readonly string Pipe = Brand.Key + ".Open.v1." +
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Environment.UserName)))[..12];
    internal static Action? RestoreWindow { get; set; }
    internal static bool Startup { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        Startup = args is ["--startup"];
        if (args.Length != 0 && !Startup) return 2;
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
                client.WriteByte(1);
            }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine("The running instance could not be contacted.");
                return 2;
            }
            return 0;
        }
        using var stop = new CancellationTokenSource();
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
                var data = new byte[1];
                if (await server.ReadAsync(data, timeout.Token) == 1 && data[0] == 1)
                    Dispatcher.UIThread.Post(() => RestoreWindow?.Invoke());
            }
            catch (OperationCanceledException) { }
            catch (IOException) { await Task.Delay(250, ct); }
        }
    }
}
