using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Interaction.Core;

public sealed record Localized(string En, string Pl)
{
    public string In(string locale) => locale == "pl" ? Pl : En;
}

public sealed record DurationRange(int Min, int Max, int Default);

public sealed record Field(string Type, Localized Label, int Min = 0, int Max = 0,
    int MaxLength = 0, string[]? Options = null);

public sealed record Module(Localized Title, Localized Description, string Category,
    DurationRange Duration, Dictionary<string, Field> Fields, Dictionary<string, JsonElement> Examples);

public sealed record InteractionSpec(string Kind, JsonElement Config, int Duration);

public sealed partial record Catalog(int Version, Dictionary<string, Module> Interactions)
{
    public static Catalog Load()
    {
        var assembly = typeof(Catalog).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("catalog.v1.json", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        var catalog = JsonSerializer.Deserialize<Catalog>(stream, Wire.Json);
        return catalog is { Version: 1 } ? catalog : throw new InvalidDataException("Invalid interaction catalog");
    }

    [GeneratedRegex(@"[\p{Cc}\p{Zl}\p{Zp}\u061c\u200e\u200f\u202a-\u202e\u2066-\u206f]", RegexOptions.CultureInvariant)]
    private static partial Regex UnsafeCharacters();

    [GeneratedRegex(@"[^\p{Z}\p{Cc}\p{Cf}\p{Co}\p{Cn}\p{M}]", RegexOptions.CultureInvariant)]
    private static partial Regex VisibleText();

    public static bool SafeText(string? text, int max, int min = 1) =>
        !string.IsNullOrWhiteSpace(text) && text.EnumerateRunes().Count() >= min &&
        text.EnumerateRunes().Count() <= max && !UnsafeCharacters().IsMatch(text) && VisibleText().IsMatch(text);

    public bool Validate(InteractionSpec spec)
    {
        if (spec.Kind is null || !Interactions.TryGetValue(spec.Kind, out var module) ||
            spec.Duration < module.Duration.Min || spec.Duration > module.Duration.Max ||
            spec.Config.ValueKind != JsonValueKind.Object)
            return false;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in spec.Config.EnumerateObject())
        {
            if (!seen.Add(item.Name) || !module.Fields.TryGetValue(item.Name, out var field) || !ValidField(item.Value, field))
                return false;
        }
        if (seen.Count != module.Fields.Count) return false;
        return spec.Kind != "quiz" || spec.Config.GetProperty("answer").GetInt32() < spec.Config.GetProperty("options").GetArrayLength();
    }

    private static bool ValidField(JsonElement value, Field field) => field.Type switch
    {
        "text" => value.ValueKind == JsonValueKind.String && SafeText(value.GetString(), field.Max, field.Min),
        "number" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n)
            && n >= field.Min && n <= field.Max,
        "select" => value.ValueKind == JsonValueKind.String && field.Options!.Contains(value.GetString()),
        "list" or "pool" => ValidList(value, field),
        _ => false
    };

    private static bool ValidList(JsonElement value, Field field)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() < field.Min || value.GetArrayLength() > field.Max)
            return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) return false;
            var text = item.GetString()!;
            if (!seen.Add(text.Trim()) || !(field.Type == "pool" ? field.Options!.Contains(text) : SafeText(text, field.MaxLength)))
                return false;
        }
        return true;
    }

    public InteractionSpec ResolveLocal(InteractionSpec spec, string locale)
    {
        if (!Validate(spec)) throw new ArgumentException("Invalid configuration");
        if (spec.Kind != "random") return spec;
        var candidates = spec.Config.GetProperty("pool");
        var selected = candidates[Random.Shared.Next(candidates.GetArrayLength())].GetString()!;
        return new InteractionSpec(selected, Interactions[selected].Examples[locale], spec.Duration);
    }
}
