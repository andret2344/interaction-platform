using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace YoursRemotely.Core;

public static partial class WebDestination
{
    [GeneratedRegex(@"\Ahttps://((?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,63})(?:[/?#](?:[A-Za-z0-9_.~:/?#@!$&()*+,;=-]|%[A-Fa-f0-9]{2})*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Address();

    [GeneratedRegex(@"%(?:[01][a-f0-9]|7f)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ControlCode();

    public static bool TryParse(string? value, out Uri? address)
    {
        address = null;
        if (value is not { Length: >= 12 and <= 512 }) return false;
        var match = Address().Match(value);
        if (!match.Success || ControlCode().IsMatch(value)) return false;
        var host = match.Groups[1].Value;
        if (host.Length > 253 || host[(host.LastIndexOf('.') + 1)..].ToLowerInvariant() is
                "localhost" or "local" or "internal" or "home" or "lan" or "arpa" or "onion" or "invalid" or "test" or "example")
            return false;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.HostNameType != UriHostNameType.Dns || uri.IsLoopback || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            !uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase)) return false;
        address = uri;
        return true;
    }
}

/// <summary>One straight-alpha RGBA8 plane. Only local file selection goes through an image codec.</summary>
public sealed partial record Watermark(int Width, int Height, byte[] Pixels)
{
    public const int MaxSide = 1024;
    public const int MaxCompressed = 16384;

    [GeneratedRegex(@"\A([1-9][0-9]{0,3})x([1-9][0-9]{0,3}):([A-Za-z0-9+/]+={0,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();

    public static string? Encode(int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (width is < 1 or > MaxSide || height is < 1 or > MaxSide || rgba.Length != width * height * 4) return null;
        using var buffer = new MemoryStream();
        using (var stream = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true)) stream.Write(rgba);
        if (buffer.Length > MaxCompressed) return null;
        return FormattableString.Invariant($"{width}x{height}:") + Convert.ToBase64String(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    // Keep the final byte separate. A decompressor may otherwise buffer trailing junk
    // and leave even a seekable input positioned past the first zlib member.
    private sealed class CheckedBuffer(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        private int Limit(int count) => (Length - Position) switch
        {
            0 => throw new InvalidDataException("Truncated pixel stream"),
            1 => Math.Min(1, count),
            var remaining => Math.Min((int)remaining - 1, count),
        };
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Limit(count));
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Limit(buffer.Length)]);
    }

    public static Watermark? Decode(string? value)
    {
        if (value is not { Length: >= 8 and <= 21858 }) return null;
        var match = Shape().Match(value);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, out var width) || width > MaxSide ||
            !int.TryParse(match.Groups[2].Value, out var height) || height > MaxSide) return null;
        var data = match.Groups[3].Value;
        try
        {
            var bytes = Convert.FromBase64String(data);
            if (bytes.Length is < 8 or > MaxCompressed || Convert.ToBase64String(bytes) != data) return null;
            using var input = new CheckedBuffer(bytes);
            using var stream = new ZLibStream(input, CompressionMode.Decompress);
            var pixels = new byte[width * height * 4];
            stream.ReadExactly(pixels);
            if (stream.ReadByte() != -1 || input.Position != input.Length) return null;

            // Some runtimes accept an incomplete wrapper once all requested bytes are available.
            uint a = 1, b = 0;
            foreach (var channel in pixels)
            {
                a = (a + channel) % 65521;
                b = (b + a) % 65521;
            }
            if (BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(^4)) != ((b << 16) | a)) return null;
            return new(width, height, pixels);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException) { return null; }
    }

    public override string ToString() => $"Watermark {Width} × {Height}";
}
