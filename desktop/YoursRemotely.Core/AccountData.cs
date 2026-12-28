namespace YoursRemotely.Core;

public sealed record AccountDevice(string Id, string Label, bool Online, string Availability, string[] Permissions,
    long ExpiresAt, bool Stopped, bool LinksBlocked);
public sealed record BrowserSession(string Id, string Label, long ExpiresAt, long CreatedAt);
public sealed record Profile(string Handle, string DisplayName, string SessionId, long SafetyRevision, bool RewardsEnabled,
    AccountDevice[] Devices, BrowserSession[] Sessions);

public sealed record AccessGrant(string Id, string DeviceId, string Label, string Direction, string[] Allowed,
    bool Available, string Availability, long ExpiresAt, bool AllowFlows, string? MemberId = null);
public sealed record Contact(string Id, string Handle, string DisplayName, string Status, bool Online, AccessGrant[] Grants);
public sealed record BlockedContact(string Id, string Handle);
public sealed record Contacts(Contact[] Connections, BlockedContact[] Blocked, long SafetyRevision);
public sealed record Participant(string Id, string Handle, string DisplayName, string Role, bool Self, bool Eligible);
public sealed record SharedGroup(string Id, string Label, string Role, Participant[] Members, AccessGrant[] Grants);
public sealed record GroupList(SharedGroup[] Groups, long SafetyRevision);
public sealed record Preset(string Id, string Label, string[] Permissions, int Revision);
public sealed record PresetList(Preset[] Presets);

public sealed record InviteLink(string Id, string Label, string Kind, string Handle, string? GroupId,
    string State, long? ExpiresAt, int Uses, int? MaxUses);
public sealed record InviteList(InviteLink[] Invitations);
public sealed record GuestLink(string Id, string Label, string DeviceId, string[] Permissions, string State,
    long? ExpiresAt, int Uses, int? MaxUses, int ActiveGuests);
public sealed record LinkList(GuestLink[] Links, long SafetyRevision);
public sealed record Visit(string Id, long CreatedAt, long ExpiresAt, long? RevokedAt);
public sealed record VisitList(Visit[] Visits);
public sealed record ActivityItem(string Id, string Kind, string Status, long CreatedAt, string Direction,
    string? Peer, string? GuestId, string? LinkId);
public sealed record SecurityEvent(string Event, long OccurredAt)
{
    private static readonly Dictionary<string, Localized> Labels = Load();

    private static Dictionary<string, Localized> Load()
    {
        using var stream = typeof(SecurityEvent).Assembly.GetManifestResourceStream("activity-events.v1.json")!;
        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, Localized>>(stream, Wire.Json)
            ?? throw new InvalidDataException("Missing activity labels");
    }

    public string Label(string locale) => Labels.TryGetValue(Event, out var text) ? text.In(locale)
        : locale == "pl" ? "Aktywność na koncie" : "Account activity";
}
public sealed record ActivityFeed(ActivityItem[] Interactions, SecurityEvent[] Audit);

/// <summary>Validate the account UI independently of the receiver. No display value becomes a command or URL.</summary>
internal static class AccountChecks
{
    internal static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException("Invalid account response");
    }

    private static bool Id(string? id) => id is { Length: 32 } && Wire.Identifier().IsMatch(id);
    private static bool Text(string? label) => Catalog.SafeText(label, 60);
    private static bool Scope(string[] scope) => scope.Length <= 64 && scope.All(s => Catalog.SafeText(s, 32)) &&
        scope.Distinct().Count() == scope.Length;
    private static bool Time(long time) => time is >= 0 and <= 253402300799;
    private static bool Grants(AccessGrant[] items, bool group = false) => items.All(g => g is not null &&
        Id(g.Id) && Id(g.DeviceId) && Text(g.Label) && g.Direction is "send" or "receive" && Time(g.ExpiresAt) &&
        AvailabilityState.Valid(g.Availability) && Scope(g.Allowed) && (group ? Id(g.MemberId) && !g.AllowFlows : g.MemberId == null));
    private static bool Roles(string role) => role is "owner" or "admin" or "member";
    private static bool Limits(long? expiry, int uses, int? max) => (!expiry.HasValue || Time(expiry.Value)) &&
        uses >= 0 && (max is null or >= 1 and <= 1000) && (!max.HasValue || uses <= max);
    internal static bool Link(GuestLink l) => l is not null && Id(l.Id) && Text(l.Label) && Id(l.DeviceId) &&
        l.State is "active" or "disabled" or "revoked" or "expired" or "used" &&
        Scope(l.Permissions) && Limits(l.ExpiresAt, l.Uses, l.MaxUses) && l.ActiveGuests is >= 0 and <= 30;
    internal static bool Invitation(InviteLink l) => l is not null && Id(l.Id) && Text(l.Handle) && Text(l.Label) &&
        l.State is "active" or "revoked" or "expired" or "used" && Limits(l.ExpiresAt, l.Uses, l.MaxUses) &&
        (l.Kind == "friend" && l.GroupId == null || l.Kind == "group" && Id(l.GroupId));
    public static bool Valid(object data, string device) => data switch
    {
        Profile p => p.SessionId == device && Text(p.Handle) && Text(p.DisplayName) && p.SafetyRevision >= 0 &&
            p.Devices.All(d => d is not null && Id(d.Id) && Text(d.Label) && Time(d.ExpiresAt) &&
                AvailabilityState.Valid(d.Availability) && Scope(d.Permissions)) && p.Devices.Count(d => d.Id == device) == 1 &&
            p.Sessions.Length <= 24 && p.Sessions.All(s => s is not null && Id(s.Id) && Text(s.Label) && Time(s.CreatedAt) && Time(s.ExpiresAt)),
        Contacts c => c.SafetyRevision >= 0 && c.Connections.Length <= 100 &&
            c.Connections.All(f => f is not null && Id(f.Id) && Text(f.Handle) && Text(f.DisplayName) &&
                f.Status is "friends" or "sent" or "received" && Grants(f.Grants)) &&
            c.Blocked.All(b => b is not null && Id(b.Id) && Text(b.Handle)),
        GroupList g => g.SafetyRevision >= 0 && g.Groups.Length <= 10 && g.Groups.All(row =>
            row is not null && Id(row.Id) && Text(row.Label) && Roles(row.Role) && row.Members.Length is >= 1 and <= 10 &&
            row.Members.All(m => m is not null && Id(m.Id) && Text(m.Handle) && Text(m.DisplayName) && Roles(m.Role) && !(m.Self && m.Eligible)) &&
            row.Members.Count(m => m.Self) == 1 && Grants(row.Grants, true)),
        PresetList l => l.Presets.Length <= 24 && l.Presets.All(p => p is not null && Id(p.Id) && Text(p.Label) &&
            p.Revision > 0 && p.Permissions.Length > 0 && Scope(p.Permissions)),
        InviteList l => l.Invitations.Length <= 300 && l.Invitations.All(Invitation),
        LinkList l => l.SafetyRevision >= 0 && l.Links.Length <= 200 && l.Links.All(Link),
        VisitList l => l.Visits.Length <= 100 && l.Visits.All(v => v is not null && Id(v.Id) && Time(v.CreatedAt) && Time(v.ExpiresAt)),
        ActivityFeed a => a.Interactions.Length <= 100 && a.Audit.Length <= 100 &&
            a.Interactions.All(i => i is not null && Id(i.Id) && Text(i.Kind) && Time(i.CreatedAt) &&
                i.Direction is "incoming" or "outgoing" && (i.Peer == null || Text(i.Peer)) &&
                (i.GuestId == null || Id(i.GuestId)) && (i.LinkId == null || Id(i.LinkId)) &&
                i.Status is "requested" or "accepted" or "executing" or "completed" or "cancelled" or "expired" or "rejected") &&
            a.Audit.All(e => e is not null && Text(e.Event) && Time(e.OccurredAt)),
        _ => false,
    };
}
