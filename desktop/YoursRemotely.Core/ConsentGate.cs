using System.Text.Json;
using static YoursRemotely.Core.Wire;

namespace YoursRemotely.Core;

/// <summary>Single-threaded receiver policy. Automatic delivery requires fresh, matching grants on every frame.</summary>
public sealed class ConsentGate(Catalog catalog, string deviceId, long enrolledUntil, IEnumerable<string> allowed, TimeProvider? clock = null)
{
    private readonly HashSet<string> _allowed = new(allowed, StringComparer.Ordinal);
    private readonly Dictionary<string, Invitation> _active = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private long _sequence;
    private string? _generation;
    private long _serverClock;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private long _timeFloor;
    private long _floorAt;
    private long _observedAt;
    private long _observedUtc;
    private bool _leaseExpired;
    private ServiceClock? _timing;
    private const int WatchdogSeconds = 5;
    private const int MaxRemembered = 65_536;

    // A wall-clock correction must not extend consent. A suspended device also has to see a fresh generation.
    private long UtcNow => _clock.GetUtcNow().ToUnixTimeSeconds();
    public long CurrentTime => _generation == null ? UtcNow : AdvanceFloor(_timing?.Now ?? UtcNow);
    public bool Fresh
    {
        get
        {
            if (_generation == null || _leaseExpired) return false;
            var elapsed = _clock.GetElapsedTime(_observedAt).TotalSeconds;
            _leaseExpired = _timing?.Now == long.MaxValue || elapsed is < 0 or >= WatchdogSeconds ||
                UtcNow - _observedUtc >= WatchdogSeconds;
            return !_leaseExpired;
        }
    }

    // Keep a separate monotonic anchor for deadlines. Restarting it on every heartbeat
    // discards fractional seconds and can freeze time when the local clock falls back.
    private long AdvanceFloor(long observed)
    {
        var at = _clock.GetTimestamp();
        if (_generation != null)
        {
            var elapsed = _clock.GetElapsedTime(_floorAt, at);
            if (_leaseExpired || elapsed < TimeSpan.Zero || observed == long.MaxValue)
            {
                _leaseExpired = true;
                return long.MaxValue;
            }
            var floor = _timeFloor + elapsed.Ticks / TimeSpan.TicksPerSecond;
            if (observed <= floor) return floor;
        }
        _floorAt = at;
        return _timeFloor = observed;
    }

    public bool RestartRequired { get; private set; }
    public bool LocalPause { get; private set; }
    public bool LocalLinksOff { get; private set; }
    public string? ServerLabel { get; private set; }
    public string[]? ServerPermissions { get; private set; }
    public long SafetyRevision { get; private set; }
    public bool ServerPaused { get; private set; }
    public string ServerAvailability { get; private set; } = "online";
    public string LocalAvailability { get; private set; } = "online";
    public bool Available => AvailabilityState.Allows(ServerAvailability) && AvailabilityState.Allows(LocalAvailability);
    public bool ServerLinksOff { get; private set; }
    public bool Paused => LocalPause || ServerPaused;
    public bool LinksOff => LocalLinksOff || ServerLinksOff;
    public IReadOnlyCollection<Invitation> Active => _active.Values;
    public IReadOnlySet<string> Allowed => _allowed;
    public string? Generation => _generation;

    public void SetLocal(bool paused, bool linksOff, string availability = "online")
    {
        LocalAvailability = availability;
        LocalPause = paused;
        LocalLinksOff = linksOff;
        foreach (var invitation in Active.ToArray())
            if (Paused || !Available || (LinksOff && invitation.Request.Source == "link"))
                Dismiss(invitation.Request.Id);
    }

    public void SetPermissions(IEnumerable<string> allowed)
    {
        _allowed.Clear();
        _allowed.UnionWith(allowed);
        foreach (var invitation in Active.ToArray())
            if (!Permits(_allowed, invitation.Request) || !AllowedSurprise(invitation.Request, invitation.Grant))
                Dismiss(invitation.Request.Id);
    }

    public void Disconnect()
    {
        _sequence = 0;
        _generation = null;
        _serverClock = 0;
        _timing = null;
        _leaseExpired = false;
        _active.Clear();
        // Keep the replay set across network failures. The same delivery may never reopen.
    }

    public void Dismiss(string id) => _active.Remove(id);

    public bool IsCurrent(string id, string generation) =>
        Fresh && _generation == generation && !Paused && Available && _active.TryGetValue(id, out var item) &&
        item.Request.Deadline > CurrentTime;

    public void Apply(StateFrame frame, long now)
    {
        try
        {
            ApplyVerified(frame, now);
        }
        catch
        {
            Disconnect();
            throw;
        }
    }

    private void ApplyVerified(StateFrame frame, long localUtc)
    {
        if (RestartRequired) throw new InvalidDataException("Receiver session limit reached");
        var data = frame.Data;
        if (data.Protocol != DeviceProtocol || frame.V != 1 || frame.Type != "state" || frame.Seq != _sequence + 1 ||
            frame.ServerTime < _serverClock || (_generation != null && frame.Timing != _timing) ||
            !AvailabilityState.Valid(data.Availability) ||
            (ServerLabel != null && data.SafetyRevision == SafetyRevision &&
                (data.Paused != ServerPaused || data.LinksSuspended != ServerLinksOff || data.Availability != ServerAvailability)) ||
            data.Role != "device" || data.DeviceId != deviceId ||
            data.ExpiresAt > enrolledUntil ||
            data.SafetyRevision < SafetyRevision || !Catalog.SafeText(data.Label, 60) ||
            !Identifier().IsMatch(data.Generation) || (_generation != null && data.Generation != _generation) ||
            data.Grants.Length > 256 || data.Requests.Length > 3 || data.Permissions.Length > 64 ||
            data.Permissions.Any(p => p == null || !catalog.Interactions.ContainsKey(p)) ||
            data.Permissions.Distinct().Count() != data.Permissions.Length ||
            data.Grants.Any(g => g is null || !Identifier().IsMatch(g.Id)) ||
            data.Grants.Select(g => g.Id).Distinct().Count() != data.Grants.Length ||
            data.Requests.Any(r => r is null || !Identifier().IsMatch(r.Id)) ||
            data.Requests.Select(r => r.Id).Distinct().Count() != data.Requests.Length)
            throw new InvalidDataException("Invalid live policy");

        // Never learn the offset from a frame. A stale snapshot cannot move the clock.
        var now = frame.Timing?.Now ?? localUtc;
        if (now == long.MaxValue || frame.ServerTime < now - WatchdogSeconds || frame.ServerTime > now + WatchdogSeconds)
            throw new ClockSkewException();
        if ((_generation != null && !Fresh) || (frame.Timing != null && frame.ServerTime < frame.Timing.IssuedAt))
            throw new InvalidDataException("Expired live policy");
        var effective = AdvanceFloor(Math.Max(frame.ServerTime, now));
        if (frame.ServerTime < effective - WatchdogSeconds) throw new ClockSkewException();
        if (data.ExpiresAt <= effective) throw new InvalidDataException("Expired live policy");
        _timing = frame.Timing;
        _sequence = frame.Seq;
        _generation = data.Generation;
        _serverClock = frame.ServerTime;
        _observedAt = _clock.GetTimestamp();
        _observedUtc = localUtc;
        ServerLabel = data.Label;
        ServerPermissions = data.Permissions;
        SafetyRevision = data.SafetyRevision;
        ServerPaused = data.Paused;
        ServerAvailability = data.Availability;
        ServerLinksOff = data.LinksSuspended;
        var grants = data.Grants.ToDictionary(g => g.Id, StringComparer.Ordinal);
        var retained = new HashSet<string>();
        foreach (var request in data.Requests)
        {
            // The bound spans reconnects. Never evict an ID to make room for a new one.
            if (_seen.Count >= MaxRemembered && !_seen.Contains(request.Id))
            {
                RestartRequired = true;
                throw new InvalidDataException("Receiver session limit reached");
            }
            var first = _seen.Add(request.Id);
            if (!first && !_active.ContainsKey(request.Id)) continue;
            if (Paused || !Available || (LinksOff && request.Source == "link") ||
                !grants.TryGetValue(request.GrantId, out var grant) || !Permitted(request, grant, data, effective))
                continue;
            if (first)
            {
                if (request.Status != "requested" || request.CreatedAt < frame.ServerTime - 30) continue;
            }
            else
            {
                var old = _active[request.Id];
                if (!Unchanged(old, request, grant)) continue;
            }
            retained.Add(request.Id);
            _active[request.Id] = new Invitation(request, grant);
        }
        foreach (var id in _active.Keys.Except(retained).ToArray()) Dismiss(id);
    }

    private bool Permitted(Delivery request, Grant grant, DeviceSnapshot device, long now) =>
        request.Source is "link" or "member" && request.Source == grant.Source &&
        (request.RunId == null || request.Source == "member" && grant.AllowFlows && Identifier().IsMatch(request.RunId)) &&
        request.Status is "requested" or "accepted" or "executing" &&
        request.Generation == device.Generation && !(grant.Source == "link" && grant.AllowFlows) &&
        grant.Permissions.Length <= device.Permissions.Length && grant.Permissions.Distinct().Count() == grant.Permissions.Length &&
        grant.Permissions.All(device.Permissions.Contains) &&
        Catalog.SafeText(grant.Sender, 60) && request.CreatedAt <= now + 1 &&
        request.Deadline > now && request.Deadline <= request.AuthorizedUntil &&
        request.AuthorizedUntil <= grant.ExpiresAt && grant.ExpiresAt <= device.ExpiresAt &&
        request.Deadline <= (request.Status switch
        {
            "requested" => request.CreatedAt + 30,
            "accepted" => now + 6,
            _ => now + request.Duration + 3,
        }) &&
        request.Kind != "random" && Permits(_allowed, request) && Permits(device.Permissions, request) &&
        Permits(grant.Permissions, request) && catalog.Validate(request.Spec) &&
        AllowedSurprise(request, grant);

    private bool AllowedSurprise(Delivery request, Grant grant) =>
        !request.Randomized || catalog.IsApprovedSurprise(request.Spec, _allowed, grant.Permissions);

    private static bool Permits(IEnumerable<string> permissions, Delivery request) =>
        permissions.Contains(request.Kind) && (!request.Randomized || permissions.Contains("random"));

    private static bool Unchanged(Invitation old, Delivery current, Grant grant) =>
        (old.Request.Status == current.Status ? current.Deadline <= old.Request.Deadline :
            old.Request.Status == "requested" || old.Request.Status == "accepted" && current.Status == "executing") &&
        old.Grant.Sender == grant.Sender && old.Grant.Source == grant.Source && old.Grant.AllowFlows == grant.AllowFlows &&
        old.Request.RunId == current.RunId && old.Request.GrantId == current.GrantId && old.Request.Kind == current.Kind &&
        old.Request.Randomized == current.Randomized && old.Request.Duration == current.Duration &&
        old.Request.CreatedAt == current.CreatedAt && old.Request.AuthorizedUntil == current.AuthorizedUntil &&
        JsonElement.DeepEquals(old.Request.Config, current.Config);
}
