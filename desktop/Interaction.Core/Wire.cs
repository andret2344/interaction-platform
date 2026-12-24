using System.Text.Json;

namespace Interaction.Core;

public static class Wire
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 16,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };
}

public sealed record Enrollment(string Id, string Label, string Token, long Expires, string[] Permissions)
{
    public override string ToString() => $"Device {Id}";
}

public sealed record Grant(string Id, string Source, string Sender, long ExpiresAt, string[] Permissions, bool AllowFlows = false);

public sealed record Delivery(string Id, string Kind, JsonElement Config, int Duration,
    bool Randomized, string GrantId, string Generation, string Source, string Status, long CreatedAt,
    long Deadline, long AuthorizedUntil, string? RunId = null)
{
    public InteractionSpec Spec => new(Kind, Config, Duration);
}

public sealed record DeviceSnapshot(string Role, string DeviceId, string Generation, long ExpiresAt,
    bool Paused, bool LinksSuspended, string[] Permissions, Grant[] Grants, Delivery[] Requests, long SafetyRevision, string Label);

public sealed record StateFrame(int V, string Type, long Seq, long ServerTime, DeviceSnapshot Data);

public sealed record Decision(string Id, string Status, long Deadline);
public sealed record SafetyState(bool Paused, bool LinksSuspended, long SafetyRevision);
public sealed record Invitation(Delivery Request, Grant Grant);
public sealed record Receipt(string Kind, string Status, DateTimeOffset Time);
