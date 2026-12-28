namespace YoursRemotely.Core;

/// <summary>Account calls are separate from transport. Only the known routes below accept the native account bearer.</summary>
public sealed partial class DeviceApi
{
    private sealed record NewInvitation(InviteLink Invitation, string Url)
    {
        public override string ToString() => "New invitation";
    }
    private sealed record NewLink(GuestLink Link, string Url)
    {
        public override string ToString() => "New Open Link";
    }

    private async Task<T> ReadAccount<T>(Enrollment device, string path, CancellationToken ct) where T : class
    {
        var result = await Send<T>(HttpMethod.Get, path, new { }, device.AccountToken, ct, 'a').ConfigureAwait(false);
        AccountChecks.Require(AccountChecks.Valid(result, device.Id));
        return result;
    }

    public Task<Profile> ProfileAsync(Enrollment device, CancellationToken ct = default) =>
        ReadAccount<Profile>(device, "me", ct);
    public Task<Contacts> ContactsAsync(Enrollment device, CancellationToken ct = default) =>
        ReadAccount<Contacts>(device, "connections", ct);
    public Task<GroupList> GroupsAsync(Enrollment device, CancellationToken ct = default) =>
        ReadAccount<GroupList>(device, "shared-groups", ct);
    public Task<InviteList> InvitationsAsync(Enrollment device, CancellationToken ct = default) =>
        ReadAccount<InviteList>(device, "invitations", ct);
    public Task<LinkList> LinksAsync(Enrollment device, CancellationToken ct = default) =>
        ReadAccount<LinkList>(device, "links?view=current", ct);
    public Task<VisitList> VisitsAsync(Enrollment device, string linkId, CancellationToken ct = default) =>
        ReadAccount<VisitList>(device, $"links/{Wire.RouteId(linkId)}/visits?view=current", ct);
    public Task<PresetList> PresetsAsync(Enrollment device, CancellationToken ct = default) =>
        ReadAccount<PresetList>(device, "presets", ct);
    public Task<ActivityFeed> ActivityAsync(Enrollment device, CancellationToken ct = default) =>
        ReadAccount<ActivityFeed>(device, "activity", ct);

    private async Task<string> Save(Enrollment device, HttpMethod method, string path, object payload,
        string? expected, CancellationToken ct)
    {
        var result = await Send<DeviceReceipt>(method, path, payload, device.AccountToken, ct, 'a').ConfigureAwait(false);
        AccountChecks.Require(expected == null || result.Id == expected);
        return Wire.RouteId(result.Id);
    }

    public Task<string> SavePresetAsync(Enrollment device, Preset? previous, string label, string[] permissions, CancellationToken ct = default) =>
        previous == null ? Save(device, HttpMethod.Post, "presets", new { label, permissions }, null, ct) :
            Save(device, HttpMethod.Put, "presets/" + Wire.RouteId(previous.Id), new { label, permissions, previous.Revision }, previous.Id, ct);

    public Task<string> CreateGroupAsync(Enrollment device, string label, CancellationToken ct = default) =>
        Save(device, HttpMethod.Post, "shared-groups", new { label }, null, ct);
    public Task ManageGroupAsync(Enrollment device, string groupId, string memberId, string action, CancellationToken ct = default) =>
        Save(device, HttpMethod.Patch, "shared-groups/" + Wire.RouteId(groupId),
            new { memberId = Wire.RouteId(memberId), action }, groupId, ct);
    public Task InviteContactAsync(Enrollment device, string handle, CancellationToken ct = default) =>
        Save(device, HttpMethod.Post, "connections", new { handle }, null, ct);
    public Task RespondAsync(Enrollment device, string contact, bool accept, CancellationToken ct = default) =>
        Save(device, HttpMethod.Patch, "connections/" + Wire.RouteId(contact), new { accept }, contact, ct);
    public Task BlockAsync(Enrollment device, string handle, CancellationToken ct = default) =>
        Save(device, HttpMethod.Post, "blocks", new { handle }, null, ct);
    public Task ReportAsync(Enrollment device, string id, string category, ReportProtection choice, CancellationToken ct = default)
    {
        var protection = choice switch
        {
            ReportProtection.None => "none",
            ReportProtection.RevokeLink => "revoke_link",
            ReportProtection.BlockSender => "block_sender",
            _ => throw new ArgumentOutOfRangeException(nameof(choice)),
        };
        return Save(device, HttpMethod.Post, $"requests/{Wire.RouteId(id)}/report", new { category, protection }, id, ct);
    }
    public Task UpdateLabelAsync(Enrollment device, string label, string[] permissions, CancellationToken ct = default) =>
        Save(device, HttpMethod.Patch, "devices/" + Wire.RouteId(device.Id), new { label, permissions }, device.Id, ct);

    public Task RemoveAsync(Enrollment device, AccountItem entity, string id, CancellationToken ct = default)
    {
        string route = entity switch
        {
            AccountItem.Device => "devices",
            AccountItem.Session => "sessions",
            AccountItem.Contact => "connections",
            AccountItem.Block => "blocks",
            AccountItem.Group => "shared-groups",
            AccountItem.GroupGrant => "group-permissions",
            AccountItem.Grant => "permissions",
            AccountItem.Invitation => "invitations",
            AccountItem.Link => "links",
            AccountItem.Visit => "guest-sessions",
            AccountItem.Preset => "presets",
            _ => throw new ArgumentOutOfRangeException(nameof(entity)),
        };
        return Save(device, HttpMethod.Delete, route + "/" + Wire.RouteId(id), new { }, id, ct);
    }

    public Task<string> GrantAsync(Enrollment device, string contact, string[] permissions, int expiresIn,
        long safetyRevision, bool allowFlows, CancellationToken ct = default) =>
        Save(device, HttpMethod.Put, $"connections/{Wire.RouteId(contact)}/permission",
            new { deviceId = device.Id, permissions, expiresIn, safetyRevision, allowFlows, delivery = "automatic" }, null, ct);

    public Task GrantGroupAsync(Enrollment device, string group, string[] memberIds, string[] permissions, int expiresIn,
        long safetyRevision, CancellationToken ct = default) =>
        Save(device, HttpMethod.Put, $"shared-groups/{Wire.RouteId(group)}/permission",
            new { deviceId = device.Id, memberIds, permissions, expiresIn, safetyRevision, delivery = "automatic" }, group, ct);

    public async Task<Decision> SubmitAsync(Enrollment device, string grantId, InteractionSpec spec, CancellationToken ct = default)
    {
        var result = await Send<Decision>(HttpMethod.Post, "requests", new
        {
            requestId = Guid.NewGuid().ToString("N"), grantId = Wire.RouteId(grantId), spec.Kind, spec.Duration, spec.Config,
        }, device.AccountToken, ct, 'a').ConfigureAwait(false);
        AccountChecks.Require(result.Status == "requested" && Wire.Identifier().IsMatch(result.Id));
        return result;
    }

    public Task CancelSentAsync(Enrollment device, string id, CancellationToken ct = default) =>
        Save(device, HttpMethod.Post, $"requests/{Wire.RouteId(id)}/cancel", new { }, id, ct);

    internal static string CheckShareUrl(Uri root, string value, char kind)
    {
        var prefix = root.GetLeftPart(UriPartial.Authority) + (kind == 'l' ? "/guest#" : "/invite#");
        AccountChecks.Require(kind is 'l' or 'f' or 'j' && value.StartsWith(prefix, StringComparison.Ordinal) &&
            Wire.ValidToken(value[prefix.Length..], kind));
        return value;
    }

    public async Task<string> IssueInvitationAsync(Enrollment device, string? groupId, string label,
        int? expiresIn, int? maxUses, CancellationToken ct = default)
    {
        var kind = groupId == null ? "friend" : "group";
        object body = groupId == null ? new { kind, label, expiresIn, maxUses }
            : new { kind, groupId = Wire.RouteId(groupId), label, expiresIn, maxUses };
        var issued = await Send<NewInvitation>(HttpMethod.Post, "invitations", body, device.AccountToken, ct, 'a').ConfigureAwait(false);
        var row = issued.Invitation;
        AccountChecks.Require(AccountChecks.Invitation(row) && row.Kind == kind && row.Label == label.Trim() &&
            row.GroupId == groupId && row.State == "active" && row.MaxUses == maxUses &&
            row.ExpiresAt.HasValue == expiresIn.HasValue);
        return CheckShareUrl(_http.BaseAddress!, issued.Url, groupId == null ? 'f' : 'j');
    }

    public async Task<string> IssueOpenLinkAsync(Enrollment device, string label, string[] permissions, long safetyRevision,
        int? expiresIn, int? maxUses, string? pin = null, CancellationToken ct = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["label"] = label, ["deviceId"] = device.Id, ["permissions"] = permissions, ["delivery"] = "automatic",
            ["expiresIn"] = expiresIn, ["maxUses"] = maxUses, ["safetyRevision"] = safetyRevision,
        };
        if (!string.IsNullOrEmpty(pin)) body["pin"] = pin;
        var issued = await Send<NewLink>(HttpMethod.Post, "links", body, device.AccountToken, ct, 'a').ConfigureAwait(false);
        var row = issued.Link;
        AccountChecks.Require(AccountChecks.Link(row) && row.DeviceId == device.Id && row.Label == label.Trim() &&
            row.State == "active" && row.MaxUses == maxUses && row.ExpiresAt.HasValue == expiresIn.HasValue &&
            row.Permissions.Order().SequenceEqual(permissions.Order()));
        return CheckShareUrl(_http.BaseAddress!, issued.Url, 'l');
    }

    public Task ChangeLinkAsync(Enrollment device, string id, bool enabled, long safetyRevision, CancellationToken ct = default) =>
        Save(device, HttpMethod.Patch, "links/" + Wire.RouteId(id), enabled ? new { enabled, safetyRevision } : new { enabled }, id, ct);

    public async Task AssignOpenLinkAsync(Enrollment device, GuestLink link, long safetyRevision, CancellationToken ct = default)
    {
        AccountChecks.Require(AccountChecks.Link(link) && link.DeviceId != device.Id && link.State is "active" or "disabled");
        var result = await Send<GuestLink>(HttpMethod.Patch, "links/" + Wire.RouteId(link.Id), new
        {
            deviceId = device.Id, previousDeviceId = link.DeviceId, delivery = "automatic", link.Permissions, safetyRevision,
        }, device.AccountToken, ct, 'a').ConfigureAwait(false);
        AccountChecks.Require(AccountChecks.Link(result) && result.Id == link.Id && result.DeviceId == device.Id &&
            result.Permissions.SequenceEqual(link.Permissions) && result.State == link.State &&
            result.ExpiresAt == link.ExpiresAt && result.MaxUses == link.MaxUses && result.Uses == link.Uses &&
            result.ActiveGuests == 0);
    }
}

public enum AccountItem { Device, Session, Contact, Block, Group, GroupGrant, Grant, Invitation, Link, Visit, Preset }
public enum ReportProtection { None, RevokeLink, BlockSender }
