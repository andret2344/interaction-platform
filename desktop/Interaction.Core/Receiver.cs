namespace Interaction.Core;

public enum ConnectionStatus { Offline, Connecting, Online, Retrying, Revoked, InvalidState }

public sealed record LocalSafety(bool Paused = false, bool LinksOff = false, bool PendingStop = false,
    bool PendingPause = false, bool PendingSuspend = false);

/// <summary>Owned by the UI synchronization context. Local withdrawal always precedes network activity.</summary>
public sealed class Receiver(IDeviceTransport api, Enrollment device, Catalog catalog, LocalSafety local) : IAsyncDisposable
{
    private readonly CancellationTokenSource _shutdown = new();
    private readonly HashSet<string> _refused = new(StringComparer.Ordinal);
    private CancellationTokenSource? _connection;
    private readonly HashSet<string> _starting = new(StringComparer.Ordinal);
    private Task? _loop;
    private long _safetyEpoch;
    public ConnectionStatus Status { get; private set; } = ConnectionStatus.Offline;
    public ConsentGate Gate { get; } = new(catalog, device.Id, device.Permissions);
    public LocalSafety Safety { get; private set; } = local;
    public event Action? Changed;
    public event Action<LocalSafety>? SafetyChanged;
    public event Action<string>? Problem;

    public void Start()
    {
        if (_loop != null) throw new InvalidOperationException("Receiver already running");
        Gate.SetLocal(Safety.Paused, Safety.LinksOff);
        _loop = RunAsync();
    }

    private void SetSafety(LocalSafety safety)
    {
        Safety = safety;
        Gate.SetLocal(safety.Paused, safety.LinksOff);
        Changed?.Invoke();
        SafetyChanged?.Invoke(safety);
    }

    public void EmergencyStop()
    {
        _safetyEpoch++;
        SetSafety(new LocalSafety(true, true, PendingStop: true));
        _connection?.Cancel();
    }

    public void Pause()
    {
        _safetyEpoch++;
        SetSafety(Safety with { Paused = true, PendingPause = true });
        _connection?.Cancel();
    }

    public void SuspendLinks()
    {
        _safetyEpoch++;
        SetSafety(Safety with { LinksOff = true, PendingSuspend = true });
        _ = SuspendOnlyAsync();
    }

    private async Task SuspendOnlyAsync()
    {
        try
        {
            await SynchronizeSafetyAsync(_shutdown.Token);
        }
        catch (Exception)
        {
            if (_shutdown.IsCancellationRequested) return;
            Problem?.Invoke("sync_pending");
            _connection?.Cancel();
        }
    }

    private async Task SynchronizeSafetyAsync(CancellationToken ct)
    {
        var epoch = _safetyEpoch;
        if (Safety.PendingStop)
        {
            await api.SafetyAsync(device, "emergency_stop", ct);
            if (epoch == _safetyEpoch) SetSafety(new LocalSafety(true, true));
            return;
        }
        if (Safety.PendingPause)
        {
            await api.SafetyAsync(device, "pause", ct);
            if (epoch == _safetyEpoch) SetSafety(Safety with { PendingPause = false });
        }
        if (Safety.PendingSuspend)
        {
            await api.SafetyAsync(device, "suspend_links", ct);
            if (epoch == _safetyEpoch) SetSafety(Safety with { PendingSuspend = false });
        }
    }

    public async Task ResumeAsync(bool links)
    {
        var epoch = _safetyEpoch;
        // Do not fetch a fresh revision on behalf of an older Resume gesture.
        if (Status != ConnectionStatus.Online || Safety.PendingStop || Safety.PendingPause || Safety.PendingSuspend)
            throw new ServiceException("safety_pending", 409);
        var revision = Gate.SafetyRevision;
        var state = await api.SafetyAsync(device, links ? "enable_links" : "resume", _shutdown.Token, revision);
        if (epoch != _safetyEpoch)
        {
            _connection?.Cancel();
            return;
        }
        SetSafety(links ? Safety with { LinksOff = state.LinksSuspended } : Safety with { Paused = state.Paused });
    }

    public void ChangeLocalPermissions(string[] allowed)
    {
        Gate.SetPermissions(allowed);
        Changed?.Invoke();
    }

    private async Task RunAsync()
    {
        var delay = 500;
        var stop = _shutdown.Token;
        while (!stop.IsCancellationRequested)
        {
            using var connection = CancellationTokenSource.CreateLinkedTokenSource(stop);
            _connection = connection;
            var ct = connection.Token;
            var terminal = false;
            try
            {
                Status = ConnectionStatus.Connecting;
                Changed?.Invoke();
                await SynchronizeSafetyAsync(ct);
                await foreach (var frame in api.ReceiveAsync(device, ct))
                {
                    if (ct.IsCancellationRequested) break;
                    Gate.Apply(frame, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    Status = ConnectionStatus.Online;
                    delay = 500;
                    foreach (var request in frame.Data.Requests)
                    {
                        if (!Gate.IsCurrent(request.Id, request.Generation) && _refused.Add(request.Id))
                            _ = CancelRemoteAsync(request);
                    }
                    Changed?.Invoke();
                }
            }
            catch (ServiceException e) when (e.Status is 401 or 403 || e.Code == "unauthorized")
            {
                Status = ConnectionStatus.Revoked;
                terminal = true;
            }
            catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException or ArgumentException)
            {
                Status = ConnectionStatus.InvalidState;
            }
            catch (Exception) { Status = ConnectionStatus.Retrying; }
            finally
            {
                Gate.Disconnect();
                _starting.Clear();
                _refused.Clear();
                _connection = null;
                if (stop.IsCancellationRequested) Status = ConnectionStatus.Offline;
                else if (Status is ConnectionStatus.Connecting or ConnectionStatus.Online) Status = ConnectionStatus.Retrying;
                Changed?.Invoke();
            }
            if (terminal || stop.IsCancellationRequested) return;
            if (ct.IsCancellationRequested) continue;
            try { await Task.Delay(delay + Random.Shared.Next(200), stop); }
            catch (OperationCanceledException) { return; }
            delay = Math.Min(15000, delay * 2);
        }
    }

    public async Task<Decision?> AcceptAsync(Delivery request)
    {
        bool Current() => Status == ConnectionStatus.Online && Gate.IsCurrent(request.Id, request.Generation);
        if (!Current() || !_starting.Add(request.Id) || _connection == null) return null;
        var ct = _connection.Token;
        try
        {
            var accepted = await api.DecideAsync(device, request, "accept", ct: ct);
            if (!Current() || accepted.Id != request.Id || accepted.Status != "accepted") return null;
            var started = await api.DecideAsync(device, request, "start", ct: ct);
            return Current() && started.Id == request.Id && started.Status == "executing" ? started : null;
        }
        catch (Exception)
        {
            if (Current()) Dismiss(request);
            return null;
        }
        finally { _starting.Remove(request.Id); }
    }

    public void Dismiss(Delivery request, bool decline = false)
    {
        Gate.Dismiss(request.Id);
        Changed?.Invoke();
        _ = CancelRemoteAsync(request, decline);
    }

    private async Task CancelRemoteAsync(Delivery request, bool decline = false)
    {
        if (_shutdown.IsCancellationRequested) return;
        try
        {
            await api.DecideAsync(device, request, decline ? "decline" : "cancel", ct: _shutdown.Token);
        }
        catch (ServiceException e) when (e.Status is 404 or 409 or 410) { }
        catch (Exception) { if (!_shutdown.IsCancellationRequested) Problem?.Invoke("sync_pending"); }
    }

    public async Task<bool> CompleteAsync(Delivery request, object result)
    {
        if (!Gate.IsCurrent(request.Id, request.Generation) || _connection == null) return false;
        var ct = _connection.Token;
        _refused.Add(request.Id);
        Gate.Dismiss(request.Id);
        Changed?.Invoke();
        try
        {
            var receipt = await api.DecideAsync(device, request, "complete", result, ct);
            return receipt.Status == "completed" && receipt.Id == request.Id;
        }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested) Problem?.Invoke("result_failed");
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Gate.Disconnect();
        _shutdown.Cancel();
        if (_loop != null) await _loop;
        _shutdown.Dispose();
    }
}
