using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using YoursRemotely.Core;
using Xunit;

namespace YoursRemotely.Tests;

public sealed class DeviceTransportTests
{
    [Theory]
    [InlineData("invitation_link_used", "Invitation link used", "Użyto linku z zaproszeniem")]
    [InlineData("interaction_reported", "Abuse report saved", "Zapisano zgłoszenie nadużycia")]
    [InlineData("group_permission_revoked", "Group permission withdrawn", "Cofnięto uprawnienia w grupie")]
    [InlineData("unknown_event", "Account activity", "Aktywność na koncie")]
    public void NotificationsUseLocalLabelsWithoutExposingUnknownEventKeys(string key, string english, string polish)
    {
        var notice = new SecurityEvent(key, 1);
        Assert.Equal(english, notice.Label("en"));
        Assert.Equal(polish, notice.Label("pl"));
    }

    private static readonly Enrollment Device = new(Guid.NewGuid().ToString("N"), "Test device", "d_" + new string('A', 43),
        DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 1800, ["message"], "a_" + new string('B', 43));

    [Fact]
    public void InvalidEnrollmentCannotBecomeAnAuthorizedSession()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Assert.True(Device.IsValid(now));
        Assert.False((Device with { Id = "../" }).IsValid(now));
        Assert.False((Device with { Token = "t_" + new string('A', 43) }).IsValid(now));
        Assert.False((Device with { Token = "d_" }).IsValid(now));
        Assert.False((Device with { Label = "\u202e" }).IsValid(now));
        Assert.False((Device with { Expires = now }).IsValid(now));
        Assert.False((Device with { Permissions = ["quiz", "quiz"] }).IsValid(now));
        Assert.False((Device with { AccountToken = Device.Token }).IsValid(now));
        Assert.False((Device with { AccountToken = "" }).IsValid(now));
        Assert.DoesNotContain(Device.AccountToken, Device.ToString());
        Assert.DoesNotContain(Device.Token, Device.ToString());
    }

    [Fact]
    public void SharingRejectsExternalHostAliasesMixedSecretsAndCommandParameters()
    {
        var root = new Uri("https://service.example.invalid/");
        var body = new string('A', 43);
        var url = new Uri(root, "invite#f_" + body).AbsoluteUri;
        Assert.True(DeviceApi.CheckShareUrl(root, url, 'f') == url);
        foreach (var invalid in new[] { url.Replace("service.", "thirdparty."), url.Replace("https:", "http:"),
            url.Replace("/invite#", "/guest#"), url.Replace("#f_", "#j_"), url + " ", url + "?next=other", url + "\n" })
            Assert.Throws<InvalidDataException>(() => DeviceApi.CheckShareUrl(root, invalid, 'f'));
    }

    private static TcpListener Listen()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return listener;
    }

    private static string Root(TcpListener listener) => $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";

    // Respond to a single local ASCII request. Never retain or print its body or headers.
    private static async Task Reply(TcpListener origin, string body, CancellationToken ct, string? redirect = null)
    {
        using var client = await origin.AcceptTcpClientAsync(ct);
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        var length = 0;
        while (await reader.ReadLineAsync(ct) is { Length: > 0 } line)
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                length = int.Parse(line.AsSpan("Content-Length:".Length));
        if (length > 0)
        {
            Assert.InRange(length, 1, 4096);
            await reader.ReadBlockAsync(new char[length], ct);
        }
        var status = redirect == null ? "200 OK" : $"307 Temporary Redirect\r\nLocation: {redirect}";
        var answer = $"HTTP/1.1 {status}\r\nConnection: close\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\n\r\n{body}";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(answer), ct);
    }

    [Fact]
    public async Task ReassigningAnOpenLinkCannotChangeItsScopeOrRestoreSpentUses()
    {
        using var origin = Listen();
        using var api = new DeviceApi(Root(origin));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;
        var original = new GuestLink(Guid.NewGuid().ToString("N"), "Test", Guid.NewGuid().ToString("N"),
            ["message"], "disabled", null, 2, 5, 0);
        var confirmed = original with { DeviceId = Device.Id };
        foreach (var invalid in new[] { original, confirmed with { Permissions = ["message", "reaction"] },
            confirmed with { State = "active" }, confirmed with { MaxUses = null }, confirmed with { Uses = 0 },
            confirmed with { ActiveGuests = 1 }, confirmed with { ExpiresAt = Device.Expires } })
        {
            var response = Reply(origin, JsonSerializer.Serialize(invalid, Wire.Json), ct);
            await Assert.ThrowsAsync<InvalidDataException>(() => api.AssignOpenLinkAsync(Device, original, 1, ct));
            await response;
        }
        var ok = Reply(origin, JsonSerializer.Serialize(confirmed, Wire.Json), ct);
        await api.AssignOpenLinkAsync(Device, original, 1, ct);
        await ok;
    }

    [Fact]
    public async Task LoginAllowsOnlyAnExactNameOrItsBoundedServiceSuffix()
    {
        using var origin = Listen();
        using var api = new DeviceApi(Root(origin));
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timer.Token;
        const string label = "Mój komputer";
        Task<Enrollment> Enroll(string name) => api.EnrollAsync("tester", Guid.NewGuid().ToString("N"), name, ct);
        foreach (var suffix in new[] { "", " (2)", " (20)", " (1)", " (03)", " (21)", " #2", " x (2)" })
        {
            var response = Reply(origin, JsonSerializer.Serialize(Device with { Label = label + suffix, Permissions = [] }, Wire.Json), ct);
            if (suffix is "" or " (2)" or " (20)") Assert.Equal(label + suffix, (await Enroll(label)).Label);
            else await Assert.ThrowsAsync<InvalidDataException>(() => Enroll(label));
            await response;
        }
        var full = string.Concat(Enumerable.Repeat("🖥", 60));
        var numbered = string.Concat(Enumerable.Repeat("🖥", 56)) + " (2)";
        var reply = Reply(origin, JsonSerializer.Serialize(Device with { Label = numbered, Permissions = [] }, Wire.Json), ct);
        Assert.Equal(numbered, (await Enroll(full)).Label);
        await reply;
    }

    [Fact]
    public async Task EnrollmentRejectsAdditionalScopesAndRedirects()
    {
        using var origin = Listen();
        using var other = Listen();
        using var api = new DeviceApi(Root(origin));
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timer.Token;
        Task<Enrollment> Enroll() => api.EnrollAsync("tester", Guid.NewGuid().ToString("N"), "Test device", ct);
        var reply = Reply(origin, JsonSerializer.Serialize(Device, Wire.Json), ct);
        await Assert.ThrowsAsync<InvalidDataException>(Enroll);
        await reply;
        reply = Reply(origin, JsonSerializer.Serialize(Device with { Label = "Something else", Permissions = [] }, Wire.Json), ct);
        await Assert.ThrowsAsync<InvalidDataException>(Enroll);
        await reply;
        reply = Reply(origin, "{}", ct, Root(other));
        var error = await Assert.ThrowsAsync<ServiceException>(Enroll);
        await reply;
        Assert.Equal(307, error.Status);
        Assert.False(other.Pending());
    }

    [Fact]
    public async Task LocallyExpiredNewEnrollmentAndUnreliableTicketDiagnoseTimeWithoutConnecting()
    {
        using var origin = Listen();
        using var api = new DeviceApi(Root(origin));
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timer.Token;
        var stale = Device with { Permissions = [], Expires = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 10 };
        var reply = Reply(origin, JsonSerializer.Serialize(stale, Wire.Json), ct);
        await Assert.ThrowsAsync<ClockSkewException>(() => api.EnrollAsync("tester", Guid.NewGuid().ToString("N"), Device.Label, ct));
        await reply;
        var ticket = new { ticket = "t_" + new string('A', 43), version = 1, expiresIn = 15,
            serverTimeMs = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeMilliseconds() };
        reply = Reply(origin, JsonSerializer.Serialize(ticket), ct);
        await using var frames = api.ReceiveAsync(Device, ct).GetAsyncEnumerator(ct);
        await Assert.ThrowsAsync<ClockSkewException>(() => frames.MoveNextAsync().AsTask());
        await reply;
        Assert.False(origin.Pending());
    }

    [Theory]
    [InlineData(-60)]
    [InlineData(60)]
    public async Task HandoffAndGuestPanelUseTheirOwnExchangeTime(int offset)
    {
        using var origin = Listen();
        using var api = new DeviceApi(Root(origin));
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timer.Token;
        var now = DateTimeOffset.UtcNow.AddSeconds(offset);
        var launch = DesktopLaunch.Parse(["--invite", "yours-remotely://invite/h_" + new string('A', 43)])!;
        // With raw local time one looks expired and the other exceeds the service lifetime.
        var expiresAt = now.ToUnixTimeSeconds() + (offset < 0 ? 30 : 1800);
        var guest = new { kind = "guest", token = "v_" + new string('B', 43), expiresAt, serverTimeMs = now.ToUnixTimeMilliseconds() };
        var reply = Reply(origin, JsonSerializer.Serialize(guest), ct);
        var access = Assert.IsType<GuestAccess>(await api.RedeemAsync(launch, ct));
        await reply;
        Assert.False(access.Expired);
        var panel = new GuestPanel(Device.Id, ["message"], true, expiresAt, false, false, null, 5, 1, []);
        reply = Reply(origin, JsonSerializer.Serialize(panel, Wire.Json), ct);
        Assert.True((await api.GuestAsync(access, ct)).CanSend);
        await reply;
        var social = new { kind = "friend", ticket = "x_" + new string('C', 43), label = "Test", group = (string?)null,
            handle = "friend", displayName = "Test", expiresAt = (long?)null, serverTimeMs = now.ToUnixTimeMilliseconds(),
            validUntil = now.ToUnixTimeSeconds() + (offset < 0 ? 30 : 600) };
        reply = Reply(origin, JsonSerializer.Serialize(social), ct);
        var preview = Assert.IsType<SocialInvitation>(await api.RedeemAsync(launch, ct));
        await reply;
        Assert.False(preview.Expired);
    }

    [Fact]
    public async Task DeviceChangesRequireAReceiptForTheSameEnrollment()
    {
        using var origin = Listen();
        using var api = new DeviceApi(Root(origin));
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timer.Token;
        var wrong = JsonSerializer.Serialize(new { id = Guid.NewGuid().ToString("N") });
        var reply = Reply(origin, wrong, ct);
        await Assert.ThrowsAsync<InvalidDataException>(() => api.UpdateAsync(Device, [], Device.Permissions, ct));
        await reply;
        reply = Reply(origin, wrong, ct);
        await Assert.ThrowsAsync<InvalidDataException>(() => api.RevokeAsync(Device, ct));
        await reply;
        reply = Reply(origin, "{}", ct);
        await Assert.ThrowsAsync<JsonException>(() => api.UpdateAsync(Device, [], Device.Permissions, ct));
        await reply;
        var correct = JsonSerializer.Serialize(new { id = Device.Id });
        reply = Reply(origin, correct, ct);
        await api.RevokeAsync(Device, ct);
        await reply;
    }

    [Fact]
    public async Task SocketRejectsMalformedTicketsAndDoesNotRedirect()
    {
        using var origin = Listen();
        using var other = Listen();
        using var api = new DeviceApi(Root(origin));
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timer.Token;
        async Task Connect()
        {
            await using var frames = api.ReceiveAsync(Device, ct).GetAsyncEnumerator(ct);
            await frames.MoveNextAsync();
        }
        var ticket = new { ticket = "invalid", expiresIn = 15, version = 1 };
        var reply = Reply(origin, JsonSerializer.Serialize(ticket), ct);
        await Assert.ThrowsAsync<InvalidDataException>(Connect);
        await reply;
        Assert.False(origin.Pending());
        var valid = ticket with { ticket = "t_" + new string('A', 43) };
        reply = Reply(origin, JsonSerializer.Serialize(valid), ct);
        var connecting = Connect();
        await reply;
        await Reply(origin, "{}", ct, Root(other) + "/ws");
        await Assert.ThrowsAsync<WebSocketException>(() => connecting);
        Assert.False(other.Pending());
    }
}
