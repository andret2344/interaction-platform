using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace YoursRemotely.Desktop.Platform;

/// <summary>Local, level-limited assets only. Never accept a path, URL, frequency or gain.</summary>
internal static class ApprovedAudio
{
    // scripts/check-assets verifies the canonical PCM layout of every bundled effect.
    private const int Rate = 22050;
    private const int HeaderSize = 44;
    private static int _playing;

    public static string Title(string name, Preferences prefs) => name switch
    {
        "chime" => prefs.L("Chime", "Dzwonki"),
        "bell" => prefs.L("Bell", "Dzwonek"),
        "pop" => prefs.L("Pop", "Pyknięcie"),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    public static async Task<bool> Play(string name, CancellationToken stop)
    {
        var path = name switch
        {
            "chime" => "Audio/chime.wav",
            "pop" => "Audio/pop.wav",
            "bell" => "Audio/bell.wav",
            _ => null
        };
        // Do not stack sounds or queue them for later playback.
        if (path == null || stop.IsCancellationRequested || Interlocked.Exchange(ref _playing, 1) != 0)
            return false;
        try
        {
            using var asset = AssetLoader.Open(Brand.Asset(path));
            using var data = new MemoryStream();
            asset.CopyTo(data);
            if (data.Length is <= HeaderSize or > HeaderSize + 4 * Rate) return false;
            return await Task.Run(() => PlayLocal(data.ToArray(), stop));
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or
            ObjectDisposedException or IOException or InvalidOperationException)
        {
            return false;
        }
        finally { Volatile.Write(ref _playing, 0); }
    }

    private static bool PlayLocal(byte[] wave, CancellationToken stop)
    {
        if (stop.IsCancellationRequested) return false;
#if WINDOWS
        using var cancel = stop.Register(() => PlaySoundW(null, 0, 0));
        // SND_MEMORY | SND_NODEFAULT. Synchronous on a worker to keep the buffer alive.
        return !stop.IsCancellationRequested && PlaySoundW(wave, 0, 0x0004 | 0x0002)
            && !stop.IsCancellationRequested;
#else
        if (!OperatingSystem.IsLinux()) return false;
        var spec = new SampleSpec { Format = 3, Rate = Rate, Channels = 1 };
        var buffer = new BufferAttributes
        {
            Maximum = uint.MaxValue, Target = Rate / 6, PreBuffer = 1, MinimumRequest = uint.MaxValue,
            Fragment = uint.MaxValue
        };
        var stream = pa_simple_new(0, Brand.Name, 1, 0, "Reaction", ref spec, 0, ref buffer, 0);
        if (stream == 0) return false;
        try
        {
            // Feed about 20 ms at once. A stop can interrupt a short effect before it finishes buffering.
            var chunk = new byte[Rate / 25];
            for (var offset = HeaderSize; offset < wave.Length && !stop.IsCancellationRequested; offset += chunk.Length)
            {
                var count = Math.Min(chunk.Length, wave.Length - offset);
                Buffer.BlockCopy(wave, offset, chunk, 0, count);
                if (pa_simple_write(stream, chunk, (nuint)count, 0) < 0) return false;
            }
            if (stop.IsCancellationRequested)
            {
                _ = pa_simple_flush(stream, 0);
                return false;
            }
            return pa_simple_drain(stream, 0) == 0;
        }
        finally { pa_simple_free(stream); }
#endif
    }

#if WINDOWS
    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern bool PlaySoundW(byte[]? sound, nint module, int flags);
#else
    [StructLayout(LayoutKind.Sequential)]
    private struct SampleSpec { public int Format; public uint Rate; public byte Channels; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BufferAttributes { public uint Maximum, Target, PreBuffer, MinimumRequest, Fragment; }

    [DllImport("libpulse-simple.so.0")]
    private static extern nint pa_simple_new(nint server, string app, int direction, nint device, string name,
        ref SampleSpec spec, nint map, ref BufferAttributes attr, nint error);
    [DllImport("libpulse-simple.so.0")]
    private static extern int pa_simple_write(nint stream, byte[] bytes, nuint count, nint error);
    [DllImport("libpulse-simple.so.0")]
    private static extern int pa_simple_flush(nint stream, nint error);
    [DllImport("libpulse-simple.so.0")]
    private static extern int pa_simple_drain(nint stream, nint error);
    [DllImport("libpulse-simple.so.0")]
    private static extern void pa_simple_free(nint stream);
#endif
}
