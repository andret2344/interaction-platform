using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Interaction.Core;

public sealed class ServiceException(string code, int status) : Exception("Service request failed")
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

public interface IDeviceTransport
{
    Task<SafetyState> SafetyAsync(Enrollment device, string action, CancellationToken ct = default, long? safetyRevision = null);
    Task<Decision> DecideAsync(Enrollment device, Delivery request, string action, object? result = null, CancellationToken ct = default);
    IAsyncEnumerable<StateFrame> ReceiveAsync(Enrollment device, CancellationToken ct);
}

/// <summary>One configured origin, no redirects, ambient credentials, cookies or external media.</summary>
public sealed class DeviceApi : IDeviceTransport, IDisposable
{
    private readonly HttpClient _http;
    private readonly Uri _socket;
    private sealed record Problem(string Error);

    public static Uri Origin(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.Query) ||
            !(uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)))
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
            MaxResponseContentBufferSize = 131072,
        };
        _http.DefaultRequestHeaders.Add("X-Interaction-Client", "1");
        _socket = new UriBuilder(root) { Path = "/ws", Scheme = root.Scheme == "https" ? "wss" : "ws", Port = root.Port }.Uri;
    }

    private async Task<T> Send<T>(HttpMethod method, string route, object payload, string? token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, route)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, Wire.Json), System.Text.Encoding.UTF8, "application/json"),
        };
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string code;
            try { code = JsonSerializer.Deserialize<Problem>(bytes, Wire.Json)?.Error ?? "unavailable"; }
            catch (JsonException) { code = "unavailable"; }
            throw new ServiceException(code, (int)response.StatusCode);
        }
        return JsonSerializer.Deserialize<T>(bytes, Wire.Json) ?? throw new InvalidDataException("Empty response");
    }

    public Task<Enrollment> EnrollAsync(string handle, string password, string label,
        string[] permissions, CancellationToken ct = default) =>
        Send<Enrollment>(HttpMethod.Post, "devices/enroll", new { handle, password, label, permissions }, null, ct);

    public Task UpdateAsync(Enrollment device, string[] permissions, string[] previousPermissions, CancellationToken ct = default) =>
        Send<JsonElement>(HttpMethod.Patch, "devices/" + device.Id, new { permissions, previousPermissions }, device.Token, ct);

    public Task RevokeAsync(Enrollment device, CancellationToken ct = default) =>
        Send<JsonElement>(HttpMethod.Delete, "devices/" + device.Id, new { }, device.Token, ct);

    public Task<SafetyState> SafetyAsync(Enrollment device, string action, CancellationToken ct = default, long? safetyRevision = null) =>
        Send<SafetyState>(HttpMethod.Post, "safety",
            safetyRevision.HasValue ? new { action, safetyRevision } : new { action }, device.Token, ct);

    public Task<Decision> DecideAsync(Enrollment device, Delivery request, string action, object? result = null,
        CancellationToken ct = default) =>
        Send<Decision>(HttpMethod.Post, "requests/" + request.Id + "/decision",
            action == "complete" ? new { request.Generation, action, result = result ?? new { } }
                                 : new { request.Generation, action }, device.Token, ct);

    public async IAsyncEnumerable<StateFrame> ReceiveAsync(Enrollment device, [EnumeratorCancellation] CancellationToken ct)
    {
        var ticket = await Send<JsonElement>(HttpMethod.Post, "socket/ticket", new { }, device.Token, ct).ConfigureAwait(false);
        using var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = false;
        using (var handshake = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            handshake.CancelAfter(TimeSpan.FromSeconds(7));
            await socket.ConnectAsync(_socket, handshake.Token).ConfigureAwait(false);
            await SendFrame(socket, new { v = 1, type = "auth", ticket = ticket.GetProperty("ticket").GetString() }, handshake.Token)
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
            yield return frame;
            // Do not acknowledge until the caller has independently validated and applied the frame.
            await SendFrame(socket, new { v = 1, type = "ack", seq = frame.Seq }, timeout.Token).ConfigureAwait(false);
        }
    }

    private static Task SendFrame(ClientWebSocket socket, object frame, CancellationToken ct) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(frame, Wire.Json)),
            WebSocketMessageType.Text, true, ct);

    public void Dispose() => _http.Dispose();
}
