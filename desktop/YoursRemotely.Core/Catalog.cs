using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace YoursRemotely.Core;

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

public sealed record Catalog(int Version, Dictionary<string, Module> Interactions)
{
    public static Catalog Load()
    {
        var assembly = typeof(Catalog).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("catalog.v1.json", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        var catalog = JsonSerializer.Deserialize<Catalog>(stream, Wire.Json);
        return catalog is { Version: 1 } ? catalog : throw new InvalidDataException("Invalid interaction catalog");
    }

    // Classify Unicode scalars, including supplementary-plane marks, tags and private-use characters.
    public static bool SafeText(string? text, int max, int min = 1)
    {
        if (string.IsNullOrEmpty(text)) return false;
        int length = 0;
        bool visible = false;
        for (int i = 0; i < text.Length;)
        {
            if (++length > max || !Rune.TryGetRuneAt(text, i, out var character)) return false;
            i += character.Utf16SequenceLength;
            if (character.Value is 0x61C or 0x200E or 0x200F or >= 0x202A and <= 0x202E or >= 0x2066 and <= 0x206F)
                return false;
            var category = Rune.GetUnicodeCategory(character);
            if (category is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                return false;
            if (category is not (UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
                or UnicodeCategory.SpaceSeparator or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark))
                visible = true;
        }
        return visible && length >= min;
    }

    public bool IsApprovedSurprise(InteractionSpec resolved, IReadOnlySet<string> allowed, string[] grant)
    {
        var surprise = Interactions["random"];
        var pool = surprise.Fields["pool"];
        return resolved.Duration >= surprise.Duration.Min && resolved.Duration <= surprise.Duration.Max &&
            pool.Options!.Contains(resolved.Kind) &&
            pool.Options!.Count(kind => allowed.Contains(kind) && grant.Contains(kind)) >= pool.Min &&
            Interactions[resolved.Kind].Examples.Values.Any(sample => JsonElement.DeepEquals(sample, resolved.Config));
    }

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
