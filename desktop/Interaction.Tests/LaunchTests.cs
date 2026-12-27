using System.Text;
using System.Text.Json;
using Interaction.Core;
using Xunit;

namespace Interaction.Tests;

public sealed class LaunchTests
{
    private static string Token(char kind) => kind + "_" + Guid.NewGuid().ToString("N") + "012345_-abc";
    private static bool Redacted(object value, string secret) => !value.ToString()!.Contains(secret);
    private const string Prefix = "interaction-platform://invite/";

    [Fact]
    public void OnlyLiteralShellActionsAreAccepted()
    {
        Assert.False(DesktopLaunch.Parse([])!.Invitation);
        var startup = DesktopLaunch.Parse(["--startup"])!;
        Assert.True(startup.Startup);
        Assert.Throws<InvalidOperationException>(() => startup.Forward(Stream.Null));
        var code = Token('h');
        var uri = Prefix + code;
        var valid = DesktopLaunch.Parse(["--invite", uri]);
        Assert.NotNull(valid);
        Assert.True(valid.Invitation);
        Assert.True(Redacted(valid, code));
        Assert.False(valid.Startup);
        foreach (var args in new string[][] { ["--other"], [uri], ["--invite"], ["--startup", uri], ["--invite", uri, "--startup"] })
            Assert.Null(DesktopLaunch.Parse(args));
        foreach (var invalid in new[] {
            uri + "\n", " " + uri, uri + "/more", uri + "?id=a", uri + "#more", uri + "\" --startup",
            uri[..^1], uri.ToUpperInvariant(), "https://invite/" + code, Prefix + "../invite/" + code,
            Prefix + "%68" + code[1..], Prefix + code[..^1] + "ę", "interaction-platform://a@invite/" + code,
            "interaction-platform://invite:10/" + code, "interaction-platform://invite\\" + code,
        })
            Assert.Null(DesktopLaunch.Parse(["--invite", invalid]));
        foreach (char kind in "agvwfljtdx") Assert.Null(DesktopLaunch.Parse(["--invite", Prefix + Token(kind)]));
    }

    [Fact]
    public async Task PrivatePipeRequiresExactlyOneBoundedCommand()
    {
        var code = Token('h');
        foreach (var cmd in new[] { DesktopLaunch.Parse([])!, DesktopLaunch.Parse(["--invite", Prefix + code])! })
        {
            using var stream = new MemoryStream();
            cmd.Forward(stream);
            stream.Position = 0;
            var parsed = await DesktopLaunch.ReadAsync(stream, CancellationToken.None);
            Assert.NotNull(parsed);
            Assert.Equal(cmd.Invitation, parsed.Invitation);
            if (parsed.Invitation) Assert.True(parsed.Code == code);
        }
        foreach (var frame in new[] { "", "\u0001x", "\u0002", "\u0003" + code, "\u0002" + Token('g'),
            "\u0002" + code + "a", "\u0002" + code[..^1], "\u0002" + code[..^1] + "Ł", new string('a', 1000) })
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(frame));
            Assert.Null(await DesktopLaunch.ReadAsync(stream, CancellationToken.None));
            Assert.InRange(stream.Position, 0, 47);
        }
    }

    [Fact]
    public void InvalidReceiptsFailClosedAndHandoffsAreRedacted()
    {
        var guest = new { kind = "guest", token = Token('v'), expiresAt = 900L };
        var friend = new { kind = "friend", handle = "test", displayName = "Test", label = "Hi", group = (string?)null,
            ticket = Token('x'), validUntil = 500L, expiresAt = (long?)null };
        Handoff Read(object source) => DeviceApi.ParseHandoff(JsonSerializer.SerializeToElement(source), 100);
        Assert.IsType<GuestAccess>(Read(guest));
        Assert.True(Redacted(Read(guest), guest.token));
        Assert.IsType<SocialInvitation>(Read(friend));
        Assert.True(Redacted(Read(friend), friend.ticket));
        foreach (var invalid in new object[] {
            guest with { token = Token('a') }, guest with { expiresAt = 100L }, guest with { expiresAt = 9000L },
            friend with { kind = "group" }, friend with { label = "\u202e" }, friend with { validUntil = 900L },
            friend with { expiresAt = 400L }, friend with { ticket = Token('h') }, friend with { kind = "other" },
            new { guest.kind, guest.token, guest.expiresAt, friend.ticket } })
            Assert.Throws<InvalidDataException>(() => Read(invalid));
    }
}
