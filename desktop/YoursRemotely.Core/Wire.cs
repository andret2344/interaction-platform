using System.Text.Json;
using System.Text.RegularExpressions;

namespace YoursRemotely.Core;

public static partial class Wire
{
    public const int DeviceProtocol = 2;
    [GeneratedRegex(@"\A[a-f0-9]{32}\z", RegexOptions.CultureInvariant)]
    internal static partial Regex Identifier();

    [GeneratedRegex(@"\A[adtfjlghvx]_[A-Za-z0-9_-]{43}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Credential();

    internal static bool ValidToken(string? value, char kind) =>
        value is { Length: 45 } && value[0] == kind && Credential().IsMatch(value);

    internal static string RouteId(string id) =>
        Identifier().IsMatch(id) ? id : throw new InvalidDataException("Invalid route identifier");

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 16,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };
}

public sealed record Enrollment(string Id, string Label, string Token, long Expires, string[] Permissions, string AccountToken = "")
{
    public bool IsValid(long now) =>
        Wire.Identifier().IsMatch(Id) && Wire.ValidToken(Token, 'd') && Wire.ValidToken(AccountToken, 'a') && Catalog.SafeText(Label, 60) &&
        Expires > now && Permissions.Length <= 64 && Permissions.All(p => p is not null) &&
        Permissions.Distinct().Count() == Permissions.Length;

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
    bool Paused, bool LinksSuspended, string[] Permissions, Grant[] Grants, Delivery[] Requests, long SafetyRevision, string Label,
    int Protocol, string Availability);

public sealed record AvailabilityState(string Availability, long SafetyRevision)
{
    public static bool Valid(string? value) => value is "online" or "away" or "dnd" or "offline";
    public static bool Allows(string? value) => value is "online" or "away";
}

public sealed record StateFrame(int V, string Type, long Seq, long ServerTime, DeviceSnapshot Data)
{
    // Only the local transport can attach evidence from this connection's ticket exchange.
    [System.Text.Json.Serialization.JsonIgnore] internal ServiceClock? Timing { get; init; }
}

public sealed record Decision(string Id, string Status, long Deadline);
public sealed record SafetyState(bool Paused, bool LinksSuspended, long SafetyRevision);
public sealed record EmailState(bool Verified, bool Pending);
public sealed record Invitation(Delivery Request, Grant Grant);
public enum ReceiptStatus { Completed, Unconfirmed, Dismissed, Stopped }
public sealed record Receipt(string Kind, ReceiptStatus Status, bool Local, DateTimeOffset Time);
