using System.Text;

namespace Interaction.Core;

/// <summary>Fixed shell entry points. No URI normalization, shell evaluation, remote origins or forwarded flags.</summary>
public sealed class DesktopLaunch
{
    private const string Prefix = "interaction-platform://invite/";
    private readonly string? _code;
    public bool Startup { get; }
    public bool Invitation => _code != null;
    internal string Code => _code ?? throw new InvalidOperationException("No invitation");

    private DesktopLaunch(bool startup = false, string? code = null) => (Startup, _code) = (startup, code);

    public static DesktopLaunch? Parse(string[] args)
    {
        if (args.Length == 0) return new();
        if (args is ["--startup"]) return new(startup: true);
        if (args is not ["--invite", { } uri] || uri.Length != Prefix.Length + 45 ||
            !uri.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        return WithCode(uri[Prefix.Length..]);
    }

    private static DesktopLaunch? WithCode(string code) =>
        Wire.ValidToken(code, 'h') ? new(code: code) : null;

    // The local pipe carries a single Open byte or an invitation byte plus 45 ASCII bytes. No startup command.
    public void Forward(Stream stream)
    {
        if (Startup) throw new InvalidOperationException("Startup cannot be forwarded");
        if (_code is null) stream.WriteByte(1);
        else stream.Write(Encoding.ASCII.GetBytes("\u0002" + _code));
    }

    public static async ValueTask<DesktopLaunch?> ReadAsync(Stream stream, CancellationToken ct)
    {
        var buffer = new byte[47];
        int used = 0;
        while (used < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(used), ct).ConfigureAwait(false);
            if (n == 0) break;
            used += n;
        }
        if (used == 1 && buffer[0] == 1) return new();
        if (used != 46 || buffer[0] != 2) return null;
        return WithCode(Encoding.ASCII.GetString(buffer, 1, 45));
    }

    public override string ToString() => Invitation ? "Desktop invitation" : Startup ? "Sign-in startup" : "Open";
}
