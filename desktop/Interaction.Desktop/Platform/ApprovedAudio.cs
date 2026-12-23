using System.Runtime.InteropServices;

namespace Interaction.Desktop.Platform;

/// <summary>Short, low-amplitude synthesized tones. No input supplies a path, URL, frequency or volume.</summary>
internal static class ApprovedAudio
{
    private const int Rate = 22050;

    public static async Task<bool> Play(string name, CancellationToken stop)
    {
        var tones = name switch
        {
            "chime" => new[] { 523.25, 659.25, 783.99 },
            "pop" => [440.0, 880.0],
            "bell" => [987.77, 739.99],
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
        var samples = Synthesize(tones, name == "pop" ? 0.1 : 0.24);
        try
        {
            return await Task.Run(() =>
            {
                if (stop.IsCancellationRequested) return false;
#if WINDOWS
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                writer.Write("RIFF"u8);
                writer.Write(36 + samples.Length);
                writer.Write("WAVEfmt "u8);
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(Rate);
                writer.Write(Rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write("data"u8);
                writer.Write(samples.Length);
                writer.Write(samples);
                using var cancel = stop.Register(() => PlaySoundW(null, 0, 0));
                return PlaySoundW(buffer.ToArray(), 0, 0x0004 | 0x0002);
#else
                if (!OperatingSystem.IsLinux()) return false;
                var spec = new SampleSpec { Format = 3, Rate = Rate, Channels = 1 };
                var stream = pa_simple_new(0, Brand.Name, 1, 0, "Reaction", ref spec, 0, 0, 0);
                if (stream == 0) return false;
                try
                {
                    if (stop.IsCancellationRequested || pa_simple_write(stream, samples, (nuint)samples.Length, 0) < 0)
                        return false;
                    while (!stop.IsCancellationRequested && pa_simple_get_latency(stream, 0) is > 10000 and < 5000000)
                        if (stop.WaitHandle.WaitOne(15)) break;
                    if (stop.IsCancellationRequested) _ = pa_simple_flush(stream, 0);
                    else _ = pa_simple_drain(stream, 0);
                    return true;
                }
                finally { pa_simple_free(stream); }
#endif
            });
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or ObjectDisposedException)
        {
            return false;
        }
    }

    private static byte[] Synthesize(double[] tones, double seconds)
    {
        var length = (int)(Rate * seconds);
        var samples = new byte[tones.Length * length * 2];
        for (var n = 0; n < tones.Length; n++)
        for (var i = 0; i < length; i++)
        {
            var t = (double)i / Rate;
            var envelope = Math.Min(1, t * 120) * Math.Exp(-5 * t / seconds) * Math.Min(1, (length - i) / 80.0);
            var amplitude = Math.Sin(2 * Math.PI * tones[n] * t) * envelope * 5500;
            BitConverter.TryWriteBytes(samples.AsSpan(2 * (n * length + i)), (short)amplitude);
        }
        return samples;
    }

#if WINDOWS
    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern bool PlaySoundW(byte[]? sound, nint module, int flags);
#else
    [StructLayout(LayoutKind.Sequential)]
    private struct SampleSpec { public int Format; public uint Rate; public byte Channels; }

    [DllImport("libpulse-simple.so.0")]
    private static extern nint pa_simple_new(nint server, string app, int direction, nint device, string name,
        ref SampleSpec spec, nint map, nint attr, nint error);
    [DllImport("libpulse-simple.so.0")]
    private static extern int pa_simple_write(nint stream, byte[] bytes, nuint count, nint error);
    [DllImport("libpulse-simple.so.0")]
    private static extern ulong pa_simple_get_latency(nint stream, nint error);
    [DllImport("libpulse-simple.so.0")]
    private static extern int pa_simple_flush(nint stream, nint error);
    [DllImport("libpulse-simple.so.0")]
    private static extern int pa_simple_drain(nint stream, nint error);
    [DllImport("libpulse-simple.so.0")]
    private static extern void pa_simple_free(nint stream);
#endif
}
