using System.Text.Json;

namespace YoursRemotely.Core;

public abstract record Handoff
{
    public abstract long Deadline { get; }
    [System.Text.Json.Serialization.JsonIgnore] internal ServiceClock? Timing { get; init; }
    public bool Expired => Deadline <= (Timing?.Now ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds());
}

public sealed record SocialInvitation(string Kind, string Handle, string DisplayName, string Label, string? Group,
    long? ExpiresAt, string Ticket, long ValidUntil) : Handoff
{
    public override long Deadline => ValidUntil;
    public override string ToString() => "Invitation preview";
}

public sealed record GuestAccess(string Token, long ExpiresAt) : Handoff
{
    public override long Deadline => ExpiresAt;
    public override string ToString() => "Temporary guest access";
}

public sealed record GuestRequest(string Id, string Kind, string Status, long CreatedAt)
{
    public bool Active => Status is "requested" or "accepted" or "executing";
}

public sealed record GuestPanel(string SessionId, string[] Permissions, bool Online, long ExpiresAt, bool SingleUse,
    bool Used, int? RemainingUses, int MaxRequests, int MaxConcurrent, GuestRequest[] Requests)
{
    [System.Text.Json.Serialization.JsonIgnore] internal ServiceClock? Timing { get; init; }
    public bool CanSend => Online && !Used && RemainingUses != 0 && Requests.Count(r => r.Active) < MaxConcurrent &&
        ExpiresAt > (Timing?.Now ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds());
}

/// <summary>Handoffs are in-memory only. A guest alias can never become an account or receiver credential.</summary>
public sealed partial class DeviceApi
{
    private sealed record JoinResult(string Kind, bool Joined);

    internal static Handoff ParseHandoff(JsonElement data, long now)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("kind", out var value) ||
            value.ValueKind != JsonValueKind.String) throw new InvalidDataException("Invalid invitation");
        if (value.GetString() == "guest")
        {
            var visit = data.Deserialize<GuestAccess>(Wire.Json)!;
            AccountChecks.Require(Wire.ValidToken(visit.Token, 'v') && visit.ExpiresAt > now &&
                visit.ExpiresAt <= now + 1805 && !data.TryGetProperty("ticket", out _));
            return visit;
        }
        var preview = data.Deserialize<SocialInvitation>(Wire.Json)!;
        AccountChecks.Require(Wire.ValidToken(preview.Ticket, 'x') && preview.ValidUntil > now &&
            preview.ValidUntil <= now + 605 && !data.TryGetProperty("token", out _) &&
            (preview.ExpiresAt == null || preview.ExpiresAt >= preview.ValidUntil && preview.ExpiresAt <= 253402300799) &&
            preview.Handle.Length is >= 3 and <= 32 && preview.Handle.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') &&
            Catalog.SafeText(preview.Label, 60) && Catalog.SafeText(preview.DisplayName, 60) &&
            (preview.Kind == "friend" && preview.Group == null || preview.Kind == "group" && Catalog.SafeText(preview.Group, 60)));
        return preview;
    }

    public async Task<Handoff> RedeemAsync(DesktopLaunch launch, CancellationToken ct = default)
    {
        var probe = new ServiceClock.Probe(TimeProvider.System);
        var result = await Send<JsonElement>(HttpMethod.Post, "handoffs/redeem", new { code = launch.Code }, null, ct).ConfigureAwait(false);
        var timing = probe.Complete(result);
        var now = timing?.Now ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (now == long.MaxValue) throw new ClockSkewException();
        return ParseHandoff(result, now) with { Timing = timing };
    }

    public async Task<bool> AcceptInvitationAsync(Enrollment device, SocialInvitation invitation, CancellationToken ct = default)
    {
        AccountChecks.Require(Wire.ValidToken(invitation.Ticket, 'x'));
        if (invitation.Expired) throw new ServiceException("handoff_expired", 410);
        var result = await Send<JoinResult>(HttpMethod.Post, "handoffs/accept", new { invitation.Ticket },
            device.AccountToken, ct, 'a').ConfigureAwait(false);
        AccountChecks.Require(result.Kind == invitation.Kind);
        return result.Joined;
    }

    public async Task<GuestPanel> GuestAsync(GuestAccess access, CancellationToken ct = default)
    {
        if (access.Expired) throw new ServiceException("link_expired", 410);
        var panel = await Send<GuestPanel>(HttpMethod.Get, "guest/session", new { }, access.Token, ct, 'v').ConfigureAwait(false);
        AccountChecks.Require(Wire.Identifier().IsMatch(panel.SessionId) && panel.ExpiresAt <= access.ExpiresAt &&
            panel.ExpiresAt > 0 && panel.MaxRequests is >= 1 and <= 20 && panel.MaxConcurrent is >= 1 and <= 3 &&
            panel.RemainingUses is null or (>= 0 and <= 1000) && panel.Permissions.Length <= 64 &&
            panel.Permissions.All(s => Catalog.SafeText(s, 32)) && panel.Permissions.Distinct().Count() == panel.Permissions.Length &&
            panel.Requests.Length <= 15 && panel.Requests.All(x => x != null && Wire.Identifier().IsMatch(x.Id) &&
                Catalog.SafeText(x.Kind, 32) && x.CreatedAt is > 0 and <= 253402300799 &&
                (x.Active || x.Status is "cancelled" or "rejected" or "completed" or "expired")) &&
            panel.Requests.Select(x => x.Id).Distinct().Count() == panel.Requests.Length);
        return panel with { Timing = access.Timing };
    }

    public async Task<Decision> SubmitGuestAsync(GuestAccess access, InteractionSpec spec, CancellationToken ct = default)
    {
        if (access.Expired) throw new ServiceException("link_expired", 410);
        var result = await Send<Decision>(HttpMethod.Post, "requests", new
        {
            requestId = Guid.NewGuid().ToString("N"), spec.Kind, spec.Duration, spec.Config,
        }, access.Token, ct, 'v').ConfigureAwait(false);
        AccountChecks.Require(result.Status == "requested" && Wire.Identifier().IsMatch(result.Id));
        return result;
    }

    public async Task CancelGuestAsync(GuestAccess access, string id, CancellationToken ct = default)
    {
        var result = await Send<DeviceReceipt>(HttpMethod.Post, $"requests/{Wire.RouteId(id)}/cancel", new { },
            access.Token, ct, 'v').ConfigureAwait(false);
        AccountChecks.Require(result.Id == id);
    }

    public async Task LeaveGuestAsync(GuestAccess access, string sessionId, CancellationToken ct = default)
    {
        var result = await Send<DeviceReceipt>(HttpMethod.Delete, "guest/session", new { }, access.Token, ct, 'v').ConfigureAwait(false);
        AccountChecks.Require(result.Id == sessionId);
    }
}
