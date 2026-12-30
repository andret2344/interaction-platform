using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace YoursRemotely.Core;

public sealed class ServiceException(string code, int status) : Exception($"Service request failed (HTTP {status})")
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

public interface IDeviceTransport
{
    Task<AvailabilityState> AvailabilityAsync(Enrollment device, string availability, long? safetyRevision, CancellationToken ct);
    Task UpdateAsync(Enrollment device, string[] permissions, string[] previousPermissions, CancellationToken ct = default);
    Task<SafetyState> SafetyAsync(Enrollment device, string action, CancellationToken ct = default, long? safetyRevision = null);
    Task<Decision> DecideAsync(Enrollment device, Delivery request, string action, object? result = null, CancellationToken ct = default);
    IAsyncEnumerable<StateFrame> ReceiveAsync(Enrollment device, CancellationToken ct);
}

/// <summary>One configured origin, no redirects, ambient credentials, cookies or external media.</summary>
public sealed partial class DeviceApi : IDeviceTransport, IDisposable
{
    private readonly HttpClient _http;
    private readonly Uri _socket;
    private sealed record Problem(string Error);
    private sealed record DeviceReceipt(string Id);
    private sealed record MailReceipt(bool Requested);
    private sealed record ResetReceipt(bool Changed);
    private sealed record LogoutReceipt(bool SignedOut);

    // Validate the literal address before Uri normalizes aliases, credentials or traversal segments.
    [GeneratedRegex(@"\A(?:https://[a-zA-Z0-9.-]+|http://(?:localhost|127\.0\.0\.1))(?::[0-9]{1,5})?/?\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex OriginPattern();

    public static Uri Origin(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 300 || !OriginPattern().IsMatch(value) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Port <= 0 ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4))
            throw new ArgumentException("Expected HTTPS origin or loopback");
        return uri;
    }

    public DeviceApi(string server)
    {
        var root = Origin(server);
        _http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseDefaultCredentials = false,
        })
        {
            BaseAddress = new Uri(root, "api/v1/"),
            Timeout = TimeSpan.FromSeconds(6),
            MaxResponseContentBufferSize = 2 * 1024 * 1024,
        };
        _http.DefaultRequestHeaders.Add("X-Yours-Remotely-Client", "1");
        _socket = new UriBuilder(root) { Path = "/ws", Scheme = root.Scheme == "https" ? "wss" : "ws", Port = root.Port }.Uri;
    }

    private async Task<T> Send<T>(HttpMethod method, string route, object payload, string? token, CancellationToken ct, char credential = 'd')
    {
        using var request = new HttpRequestMessage(method, route)
        {
            Content = method == HttpMethod.Get ? null :
                new StringContent(JsonSerializer.Serialize(payload, Wire.Json), System.Text.Encoding.UTF8, "application/json"),
        };
        if (token != null)
        {
            if (!Wire.ValidToken(token, credential)) throw new InvalidDataException("Invalid credential");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        if (credential != 'a' && bytes.Length > 131072) throw new InvalidDataException("Oversized response");
        if (!response.IsSuccessStatusCode)
        {
            string code;
            try { code = JsonSerializer.Deserialize<Problem>(bytes, Wire.Json)?.Error ?? "unavailable"; }
            catch (JsonException) { code = "unavailable"; }
            throw new ServiceException(code, (int)response.StatusCode);
        }
        return JsonSerializer.Deserialize<T>(bytes, Wire.Json) ?? throw new InvalidDataException("Empty response");
    }

    public Task<Enrollment> RegisterAsync(string handle, string password, string label,
        string locale, string? email = null, CancellationToken ct = default) =>
        Authenticate("devices/register", string.IsNullOrWhiteSpace(email)
            ? new { handle, password, label, locale }
            : new { handle, password, label, locale, email }, label, ct);

    public Task<EmailState> EmailAsync(Enrollment device, CancellationToken ct = default) =>
        Send<EmailState>(HttpMethod.Get, "me/email", new { }, device.Token, ct);

    public async Task RequestEmailAsync(Enrollment device, string email, string password, CancellationToken ct = default)
    {
        var result = await Send<MailReceipt>(HttpMethod.Post, "me/email", new { email, password }, device.Token, ct).ConfigureAwait(false);
        if (!result.Requested) throw new InvalidDataException("Email request failed");
    }

    public async Task VerifyEmailAsync(Enrollment device, string code, CancellationToken ct = default)
    {
        var result = await Send<EmailState>(HttpMethod.Post, "me/email/verify", new { code }, device.Token, ct).ConfigureAwait(false);
        if (!result.Verified || result.Pending) throw new InvalidDataException("Verification failed");
    }

    public async Task RecoverAsync(string email, CancellationToken ct = default)
    {
        var result = await Send<MailReceipt>(HttpMethod.Post, "auth/recover", new { email }, null, ct).ConfigureAwait(false);
        if (!result.Requested) throw new InvalidDataException("Recovery request failed");
    }

    public async Task ResetAsync(string email, string code, string newPassword, CancellationToken ct = default)
    {
        var result = await Send<ResetReceipt>(HttpMethod.Post, "auth/reset", new { email, code, newPassword }, null, ct).ConfigureAwait(false);
        if (!result.Changed) throw new InvalidDataException("Reset failed");
    }

    public async Task LogoutAllAsync(Enrollment device, string password, CancellationToken ct = default)
    {
        var result = await Send<LogoutReceipt>(HttpMethod.Post, "auth/logout-all", new { password }, device.Token, ct).ConfigureAwait(false);
        if (!result.SignedOut) throw new InvalidDataException("Logout failed");
    }

    public Task<Enrollment> EnrollAsync(string handle, string password, string label, CancellationToken ct = default) =>
        Authenticate("devices/enroll", new { handle, password, label }, label, ct);

    private async Task<Enrollment> Authenticate(string route, object body, string label, CancellationToken ct)
    {
        var device = await Send<Enrollment>(HttpMethod.Post, route, body, null, ct)
            .ConfigureAwait(false);
        if (!device.IsValid(0) || !MatchesLabel(label.Trim(), device.Label) ||
            device.Permissions.Length != 0)
            throw new InvalidDataException("Unexpected enrollment response");
        // Never restore or enroll a locally expired credential using a transport clock.
        if (device.Expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()) throw new ClockSkewException();
        return device;
    }

    // The service disambiguates duplicate names within the 20 current devices.
    private static bool MatchesLabel(string requested, string assigned)
    {
        if (assigned == requested) return true;
        for (int index = 2; index <= 20; index++)
        {
            var suffix = FormattableString.Invariant($" ({index})");
            if (!assigned.EndsWith(suffix, StringComparison.Ordinal)) continue;
            return assigned == string.Concat(requested.EnumerateRunes().Take(60 - suffix.Length)) + suffix;
        }
        return false;
    }

    public Task UpdateAsync(Enrollment device, string[] permissions, string[] previousPermissions, CancellationToken ct = default) =>
        ChangeDevice(HttpMethod.Patch, device, new { permissions, previousPermissions }, ct);

    public Task RevokeAsync(Enrollment device, CancellationToken ct = default) =>
        ChangeDevice(HttpMethod.Delete, device, new { }, ct);

    private async Task ChangeDevice(HttpMethod method, Enrollment device, object body, CancellationToken ct)
    {
        var route = "devices/" + Wire.RouteId(device.Id);
        var receipt = await Send<DeviceReceipt>(method, route, body, device.Token, ct).ConfigureAwait(false);
        if (receipt.Id != device.Id) throw new InvalidDataException("Unconfirmed device change");
    }

    public Task<AvailabilityState> AvailabilityAsync(Enrollment device, string availability, long? safetyRevision, CancellationToken ct) =>
        Send<AvailabilityState>(HttpMethod.Patch, "availability",
            safetyRevision.HasValue ? new { availability, safetyRevision } : new { availability }, device.Token, ct);

    public Task<SafetyState> SafetyAsync(Enrollment device, string action, CancellationToken ct = default, long? safetyRevision = null) =>
        Send<SafetyState>(HttpMethod.Post, "safety",
            safetyRevision.HasValue ? new { action, safetyRevision } : new { action }, device.Token, ct);

    public Task<Decision> DecideAsync(Enrollment device, Delivery request, string action, object? result = null,
        CancellationToken ct = default) =>
        Send<Decision>(HttpMethod.Post, "requests/" + Wire.RouteId(request.Id) + "/decision",
            action == "complete" ? new { request.Generation, action, result = result ?? new { } }
                                 : new { request.Generation, action }, device.Token, ct);

    public async IAsyncEnumerable<StateFrame> ReceiveAsync(Enrollment device, [EnumeratorCancellation] CancellationToken ct)
    {
        var probe = new ServiceClock.Probe(TimeProvider.System);
        var ticket = await Send<JsonElement>(HttpMethod.Post, "socket/ticket", new { protocol = Wire.DeviceProtocol }, device.Token, ct).ConfigureAwait(false);
        var value = ticket.GetProperty("ticket").GetString();
        if (ticket.GetProperty("version").GetInt32() != 1 || ticket.GetProperty("expiresIn").GetInt32() is <= 0 or > 15 ||
            !Wire.ValidToken(value, 't')) throw new InvalidDataException("Invalid socket ticket");
        var timing = probe.Complete(ticket);
        using var transport = new HttpMessageInvoker(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        using var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = false;
        using (var handshake = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            handshake.CancelAfter(TimeSpan.FromSeconds(7));
            await socket.ConnectAsync(_socket, transport, handshake.Token).ConfigureAwait(false);
            await SendFrame(socket, new { v = 1, type = "auth", ticket = value }, handshake.Token)
                .ConfigureAwait(false);
        }

        var bytes = new byte[131072];
        while (!ct.IsCancellationRequested)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var length = 0;
            ValueWebSocketReceiveResult result;
            do
            {
                if (length == bytes.Length) throw new InvalidDataException("Large socket frame");
                result = await socket.ReceiveAsync(bytes.AsMemory(length), timeout.Token).ConfigureAwait(false);
                if (result.MessageType != WebSocketMessageType.Text) throw new IOException("Socket closed");
                length += result.Count;
            } while (!result.EndOfMessage);

            using var json = JsonDocument.Parse(bytes.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
            var root = json.RootElement;
            if (root.GetProperty("type").GetString() == "error")
                throw new ServiceException(root.GetProperty("error").GetString() ?? "unavailable", 409);
            var frame = root.Deserialize<StateFrame>(Wire.Json) ?? throw new InvalidDataException("No state");
            yield return frame with { Timing = timing };
            // Do not acknowledge until the caller has independently validated and applied the frame.
            await SendFrame(socket, new { v = 1, type = "ack", seq = frame.Seq }, timeout.Token).ConfigureAwait(false);
        }
    }

    private static Task SendFrame(ClientWebSocket socket, object frame, CancellationToken ct) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(frame, Wire.Json)),
            WebSocketMessageType.Text, true, ct);

    public void Dispose() => _http.Dispose();
}
