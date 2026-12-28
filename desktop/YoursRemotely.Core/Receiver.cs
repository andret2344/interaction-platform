using System.Text.Json.Serialization;

namespace YoursRemotely.Core;

public enum ConnectionStatus { Offline, Connecting, Online, Retrying, Revoked, InvalidState, ClockSkew, RestartRequired, UpdateRequired }

// Constructor defaults apply only to a new profile. A partial saved policy cannot silently clear a veto.
public sealed record LocalSafety(
    [property: JsonRequired] bool Paused = false,
    [property: JsonRequired] bool LinksOff = false,
    [property: JsonRequired] bool PendingStop = false,
    [property: JsonRequired] bool PendingPause = false,
    [property: JsonRequired] bool PendingSuspend = false,
    [property: JsonRequired] string Availability = "online",
    [property: JsonRequired] bool PendingAvailability = false)
{
    [JsonIgnore]
    public bool Pending => PendingStop || PendingPause || PendingSuspend || PendingAvailability;

    // A local veto can survive a new enrollment. Commands addressed to an old account cannot.
    public LocalSafety ForNewEnrollment() => new(Paused, LinksOff, Availability: Availability,
        PendingAvailability: !AvailabilityState.Allows(Availability));
}

/// <summary>Owned by the UI synchronization context. Local withdrawal always precedes network activity.</summary>
public sealed class Receiver(IDeviceTransport api, Enrollment device, Catalog catalog, LocalSafety local, TimeProvider? clock = null) : IAsyncDisposable
{
    private readonly CancellationTokenSource _shutdown = new();
    private readonly HashSet<string> _refused = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private CancellationTokenSource? _connection;
    private CancellationTokenSource? _backoff;
    private readonly HashSet<string> _starting = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Decision> _started = new(StringComparer.Ordinal);
    private readonly Queue<long> _attempts = new();
    private Task? _loop;
    private long _safetyEpoch;
    private long _confirmedSafetyRevision;
    private bool _resuming;
    public ConnectionStatus Status { get; private set; } = ConnectionStatus.Offline;
    public ConsentGate Gate { get; } = new(catalog, device.Id, device.Expires, device.Permissions, clock);
    public LocalSafety Safety { get; private set; } = local;
    // HTTP can confirm a withdrawal before the next socket snapshot carries its revision.
    // A new opt-in must be based on the displayed policy, never on a hidden newer version.
    public bool CanResume => !_resuming && Status == ConnectionStatus.Online && Gate.Fresh &&
        !Safety.Pending && Gate.SafetyRevision >= _confirmedSafetyRevision;
    // The start receipt and the current authoritative socket snapshot must agree. Either can arrive first.
    public IEnumerable<Invitation> Running => Gate.Active.Where(item => IsRunning(item.Request));
    private bool IsRunning(Delivery request) => request.Status == "executing" &&
        Gate.IsCurrent(request.Id, request.Generation) && _started.TryGetValue(request.Id, out var receipt) &&
        request.Deadline == receipt.Deadline;

    public event Action? Changed;
    public event Action<LocalSafety>? SafetyChanged;
    public event Action<string[]>? PermissionsChanged;
    public bool SavingPermissions { get; private set; }
    public event Action<string>? Problem;

    public void Start()
    {
        if (_loop != null) throw new InvalidOperationException("Receiver already running");
        Gate.SetLocal(Safety.Paused, Safety.LinksOff, Safety.Availability);
        _loop = RunAsync();
    }

    private void SetSafety(LocalSafety safety)
    {
        Safety = safety;
        Gate.SetLocal(safety.Paused, safety.LinksOff, safety.Availability);
        Changed?.Invoke();
        SafetyChanged?.Invoke(safety);
    }

    public void EmergencyStop()
    {
        _safetyEpoch++;
        SetSafety(Safety with { Paused = true, LinksOff = true, PendingStop = true, PendingPause = false, PendingSuspend = false });
        _connection?.Cancel();
        _backoff?.Cancel();
    }

    public void Pause()
    {
        _safetyEpoch++;
        SetSafety(Safety with { Paused = true, PendingPause = true });
        _connection?.Cancel();
        _backoff?.Cancel();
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

    // A 2xx response alone is not confirmation of the requested consent state.
    private async Task<SafetyState> ConfirmSafetyAsync(string action, CancellationToken ct, long? expected = null)
    {
        var before = Gate.SafetyRevision;
        var state = await api.SafetyAsync(device, action, ct, expected);
        var confirmed = action switch
        {
            "emergency_stop" => state.Paused && state.LinksSuspended,
            "pause" => state.Paused,
            "suspend_links" => state.LinksSuspended,
            "resume" => !state.Paused,
            "enable_links" => !state.LinksSuspended,
            _ => false,
        };
        if (!confirmed || state.SafetyRevision <= before || (expected != null && state.SafetyRevision != expected + 1))
            throw new InvalidDataException("Unconfirmed safety change");
        _confirmedSafetyRevision = Math.Max(_confirmedSafetyRevision, state.SafetyRevision);
        return state;
    }

    private async Task SynchronizeSafetyAsync(CancellationToken ct)
    {
        var epoch = _safetyEpoch;
        if (Safety.PendingStop)
        {
            await ConfirmSafetyAsync("emergency_stop", ct);
            if (epoch != _safetyEpoch) return;
            SetSafety(Safety with { Paused = true, LinksOff = true, PendingStop = false });
        }
        if (Safety.PendingPause)
        {
            await ConfirmSafetyAsync("pause", ct);
            if (epoch == _safetyEpoch) SetSafety(Safety with { PendingPause = false });
        }
        if (Safety.PendingSuspend)
        {
            await ConfirmSafetyAsync("suspend_links", ct);
            if (epoch == _safetyEpoch) SetSafety(Safety with { PendingSuspend = false });
        }
        if (epoch == _safetyEpoch && Safety.PendingAvailability)
        {
            var value = Safety.Availability;
            if (AvailabilityState.Allows(value)) throw new InvalidDataException("Never queue a relaxation");
            var state = await api.AvailabilityAsync(device, value, null, ct);
            if (state.Availability != value) throw new InvalidDataException("Unconfirmed availability");
            _confirmedSafetyRevision = Math.Max(_confirmedSafetyRevision, state.SafetyRevision);
            if (epoch == _safetyEpoch) SetSafety(Safety with { PendingAvailability = false });
        }
    }

    public async Task SetAvailabilityAsync(string value, long displayedRevision)
    {
        if (!AvailabilityState.Valid(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (!AvailabilityState.Allows(value))
        {
            _safetyEpoch++;
            SetSafety(Safety with { Availability = value, PendingAvailability = true });
            _connection?.Cancel();
            _backoff?.Cancel();
            return;
        }
        if (!CanResume || displayedRevision != Gate.SafetyRevision) throw new ServiceException("safety_changed", 409);
        var epoch = _safetyEpoch;
        var generation = Gate.Generation;
        _resuming = true;
        try
        {
            Changed?.Invoke();
            var state = await api.AvailabilityAsync(device, value, displayedRevision, _shutdown.Token);
            if (state.Availability != value || state.SafetyRevision != displayedRevision + 1 ||
                epoch != _safetyEpoch || !Gate.Fresh || Gate.Generation != generation || Gate.SafetyRevision > state.SafetyRevision)
                throw new ServiceException("safety_changed", 409);
            _confirmedSafetyRevision = Math.Max(_confirmedSafetyRevision, state.SafetyRevision);
            SetSafety(Safety with { Availability = value });
        }
        finally
        {
            _resuming = false;
            Changed?.Invoke();
        }
    }

    public async Task ResumeAsync(bool links, long? displayedRevision = null)
    {
        var epoch = _safetyEpoch;
        if (!CanResume) throw new ServiceException("safety_pending", 409);
        var revision = displayedRevision ?? Gate.SafetyRevision;
        if (revision != Gate.SafetyRevision) throw new ServiceException("safety_changed", 409);
        var generation = Gate.Generation;
        _resuming = true;
        try
        {
            Changed?.Invoke();
            var state = await ConfirmSafetyAsync(links ? "enable_links" : "resume", _shutdown.Token, revision);
            if (epoch != _safetyEpoch || !Gate.Fresh || Gate.Generation != generation ||
                Gate.SafetyRevision > state.SafetyRevision)
            {
                _connection?.Cancel();
                return;
            }
            SetSafety(links ? Safety with { LinksOff = state.LinksSuspended } : Safety with { Paused = state.Paused });
        }
        finally
        {
            _resuming = false;
            Changed?.Invoke();
        }
    }

    private void SetPermissions(string[] allowed)
    {
        Gate.SetPermissions(allowed);
        Changed?.Invoke();
        PermissionsChanged?.Invoke(allowed);
    }

    public async Task UpdatePermissionsAsync(string[] selected)
    {
        if (SavingPermissions) throw new ServiceException("device_busy", 409);
        var ct = _shutdown.Token;
        var previous = Gate.ServerPermissions;
        var generation = Gate.Generation;
        var epoch = _safetyEpoch;
        var requested = selected.ToArray();
        SavingPermissions = true;
        try
        {
            // Withdraw immediately. Network failure can never restore a local permission.
            var retained = Gate.Allowed.Intersect(requested);
            if (previous != null) retained = retained.Intersect(previous);
            SetPermissions(retained.ToArray());
            if (previous == null || Status != ConnectionStatus.Online || !Gate.Fresh)
                throw new ServiceException("confirmation_required", 409);

            await api.UpdateAsync(device, requested, previous, ct);
            ct.ThrowIfCancellationRequested();
            // An older confirmation cannot expand access after Stop, disconnection or a new connection.
            if (epoch != _safetyEpoch || generation != Gate.Generation || !Gate.Fresh)
                throw new ServiceException("confirmation_required", 409);
            SetPermissions(requested);
        }
        finally
        {
            SavingPermissions = false;
            if (!ct.IsCancellationRequested) Changed?.Invoke();
        }
    }

    private async Task RunAsync()
    {
        var delay = 500;
        var firstAttempt = true;
        var stop = _shutdown.Token;
        while (!stop.IsCancellationRequested)
        {
            using var connection = CancellationTokenSource.CreateLinkedTokenSource(stop);
            _connection = connection;
            var ct = connection.Token;
            var terminal = false;
            try
            {
                // Keep the tray menu stable across repeated offline attempts.
                Status = Gate.RestartRequired ? ConnectionStatus.RestartRequired :
                    Status == ConnectionStatus.ClockSkew ? ConnectionStatus.ClockSkew :
                    firstAttempt ? ConnectionStatus.Connecting : ConnectionStatus.Retrying;
                firstAttempt = false;
                Changed?.Invoke();
                await SynchronizeSafetyAsync(ct);
                if (Gate.RestartRequired)
                {
                    // A fresh socket cannot reset this receiver's replay set. A local withdrawal
                    // cancels this wait and runs the HTTP safety synchronization above again.
                    await Task.Delay(Timeout.Infinite, ct);
                    continue;
                }
                await foreach (var frame in api.ReceiveAsync(device, ct))
                {
                    if (ct.IsCancellationRequested) break;
                    Gate.Apply(frame, _clock.GetUtcNow().ToUnixTimeSeconds());
                    Status = ConnectionStatus.Online;
                    delay = 500;
                    foreach (var id in _started.Keys.Where(id => !Gate.IsCurrent(id, frame.Data.Generation)).ToArray())
                        _started.Remove(id);
                    foreach (var request in frame.Data.Requests)
                    {
                        if (!Gate.IsCurrent(request.Id, request.Generation))
                        {
                            if (_refused.Add(request.Id)) _ = CancelRemoteAsync(request);
                        }
                        else if (request.Status == "requested" && !_started.ContainsKey(request.Id) && _starting.Add(request.Id))
                        {
                            _ = StartAuthorizedAsync(request, ct);
                        }
                    }
                    Changed?.Invoke();
                }
            }
            catch (ServiceException e) when (e.Code == "update_required")
            {
                Status = ConnectionStatus.UpdateRequired;
                terminal = true;
            }
            catch (ServiceException e) when (e.Status is 401 or 403 || e.Code == "unauthorized")
            {
                Status = ConnectionStatus.Revoked;
                terminal = true;
            }
            catch (ClockSkewException) { Status = ConnectionStatus.ClockSkew; }
            catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException or ArgumentException)
            {
                Status = ConnectionStatus.InvalidState;
            }
            catch (Exception) { Status = ConnectionStatus.Retrying; }
            finally
            {
                Gate.Disconnect();
                _starting.Clear();
                _started.Clear();
                _refused.Clear();
                _connection = null;
                if (stop.IsCancellationRequested) Status = ConnectionStatus.Offline;
                else if (!terminal && Gate.RestartRequired) Status = ConnectionStatus.RestartRequired;
                else if (Status is ConnectionStatus.Connecting or ConnectionStatus.Online) Status = ConnectionStatus.Retrying;
                Changed?.Invoke();
            }
            if (terminal || stop.IsCancellationRequested) return;
            if (ct.IsCancellationRequested) continue;
            using var backoff = CancellationTokenSource.CreateLinkedTokenSource(stop);
            _backoff = backoff;
            try { await Task.Delay(delay + Random.Shared.Next(200), backoff.Token); }
            catch (OperationCanceledException) { if (stop.IsCancellationRequested) return; }
            finally { _backoff = null; }
            delay = Math.Min(15000, delay * 2);
        }
    }

    private async Task StartAuthorizedAsync(Delivery request, CancellationToken ct)
    {
        bool Current() => !ct.IsCancellationRequested && Status == ConnectionStatus.Online &&
            Gate.IsCurrent(request.Id, request.Generation);
        try
        {
            // Mirror the account ceiling locally, including across socket reconnects.
            var now = _clock.GetTimestamp();
            while (_attempts.TryPeek(out var oldest) && _clock.GetElapsedTime(oldest, now).TotalSeconds >= 60)
                _attempts.Dequeue();
            if (_attempts.Count >= 30 || !Current()) return;
            _attempts.Enqueue(now);
            var claim = await api.DecideAsync(device, request, "claim", ct: ct);
            if (!Current() || claim.Id != request.Id || claim.Status != "accepted" ||
                claim.Deadline <= Gate.CurrentTime || claim.Deadline > Gate.CurrentTime + 7 ||
                claim.Deadline > request.AuthorizedUntil) return;
            var started = await api.DecideAsync(device, request, "start", ct: ct);
            if (Current() && started.Id == request.Id && started.Status == "executing" &&
                started.Deadline > Gate.CurrentTime && started.Deadline <= request.AuthorizedUntil &&
                started.Deadline <= Gate.CurrentTime + request.Duration + 3)
                _started[request.Id] = started;
        }
        catch (Exception) { /* An uncertain start must never be retried. */ }
        finally
        {
            _starting.Remove(request.Id);
            if (!_started.ContainsKey(request.Id) && Gate.Generation == request.Generation)
            {
                Gate.Dismiss(request.Id);
                if (_refused.Add(request.Id)) _ = CancelRemoteAsync(request);
            }
            if (!_shutdown.IsCancellationRequested) Changed?.Invoke();
        }
    }

    public void Dismiss(Delivery request)
    {
        Gate.Dismiss(request.Id);
        _started.Remove(request.Id);
        Changed?.Invoke();
        if (_refused.Add(request.Id)) _ = CancelRemoteAsync(request);
    }

    private async Task CancelRemoteAsync(Delivery request)
    {
        if (_shutdown.IsCancellationRequested) return;
        try
        {
            await api.DecideAsync(device, request, "cancel", ct: _shutdown.Token);
        }
        catch (ServiceException e) when (e.Status is 404 or 409 or 410) { }
        catch (Exception) { if (!_shutdown.IsCancellationRequested) Problem?.Invoke("sync_pending"); }
    }

    public async Task<bool> CompleteAsync(Delivery request, object result)
    {
        if (!IsRunning(request) || _connection == null) return false;
        _started.Remove(request.Id);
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
        Changed?.Invoke();
        _shutdown.Cancel();
        if (_loop != null) await _loop;
        _shutdown.Dispose();
    }
}
