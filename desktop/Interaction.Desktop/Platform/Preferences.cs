using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Interaction.Core;
#if WINDOWS
using Microsoft.Win32;
#endif

namespace Interaction.Desktop.Platform;

internal static class Brand
{
    public const string Name = "Interaction Platform";
    public const string Key = "InteractionPlatform";
    public static Uri Asset(string file) => new($"avares://Interaction.Desktop/Assets/{file}");
}

internal sealed class Preferences
{
    public string Locale { get; set; } = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pl" ? "pl" : "en";
    public string Accent { get; set; } = "violet";
    public string Appearance { get; set; } = "system";
    public bool CloseToTray { get; set; } = true;
    public bool StartMinimized { get; set; }
    public string StopShortcut { get; set; } = "off";
    [JsonRequired] public bool RememberSignIn { get; set; } = true;
    public bool Notifications { get; set; } = true;
    public HashSet<string> MutedKinds { get; set; } = [];
    public bool NotifyFor(string kind) => Notifications && !MutedKinds.Contains(kind);
    public bool ReducedMotion { get; set; }
    public WindowPlacement? MainWindow { get; set; }
    public bool Onboarded { get; set; }
    public string? EncryptedDevice { get; set; }
    [JsonRequired] public LocalSafety Safety { get; set; } = new();
    [JsonRequired] public string[] Permissions { get; set; } = [];
    public string L(string english, string polish) => Locale == "pl" ? polish : english;

    private static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Brand.Key);
    public static Preferences Load(out bool failed) => LoadFrom(DirectoryPath, out failed);

    internal static Preferences LoadFrom(string directory, out bool failed)
    {
        var path = Path.Combine(directory, "preferences.json");
        failed = false;
        try
        {
            // A failed replace may have left an older, less restrictive profile.
            // Neither file is safe to use for unattended startup in that case.
            if (File.Exists(path + ".new")) throw new JsonException();
            var prefs = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path), Wire.Json)
                ?? throw new JsonException();
            if (prefs.MainWindow is { Valid: false }) prefs.MainWindow = null;
            if (!prefs.RememberSignIn) prefs.EncryptedDevice = null;
            var safety = prefs.Safety;
            if (prefs.Appearance is not ("system" or "light" or "dark") ||
                prefs.StopShortcut is not ("off" or "F8" or "F9" or "F10") ||
                prefs.Locale is not ("en" or "pl") || prefs.Accent is not ("violet" or "ocean" or "forest") ||
                prefs.MutedKinds.Count > 64 || prefs.MutedKinds.Any(kind => !Catalog.SafeText(kind, 32)) ||
                prefs.Permissions.Length > 64 || prefs.Permissions.Any(string.IsNullOrWhiteSpace) ||
                prefs.Permissions.Distinct(StringComparer.Ordinal).Count() != prefs.Permissions.Length ||
                !AvailabilityState.Valid(safety.Availability) || (safety.PendingAvailability && AvailabilityState.Allows(safety.Availability)) ||
                (safety.PendingStop && (!safety.Paused || !safety.LinksOff)) ||
                (safety.PendingPause && !safety.Paused) || (safety.PendingSuspend && !safety.LinksOff))
                throw new JsonException();
            return prefs;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return new Preferences();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            failed = true;
            return new Preferences { Safety = new LocalSafety(true, true) };
        }
    }

    public bool Save() => SaveTo(DirectoryPath);

    internal bool SaveTo(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "preferences.json");
            var temp = path + ".new";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(stream.SafeFileHandle, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                JsonSerializer.Serialize(stream, this, Wire.Json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; }
    }

    // The origin is only inside the DPAPI payload. Ignore the obsolete clear-text 0.1 preference.
    private sealed record Stored(string Server, Enrollment Device);

    public void Remember(Enrollment? device)
    {
        EncryptedDevice = null;
#if WINDOWS
        if (device != null)
        {
            var raw = JsonSerializer.SerializeToUtf8Bytes(new Stored(ServiceOrigin.Authority, device), Wire.Json);
            try
            {
                EncryptedDevice = Convert.ToBase64String(ProtectedData.Protect(raw, null, DataProtectionScope.CurrentUser));
            }
            finally { CryptographicOperations.ZeroMemory(raw); }
        }
#endif
    }

    public Enrollment? Restore()
    {
#if WINDOWS
        if (!RememberSignIn || EncryptedDevice == null) return null;
        var raw = ProtectedData.Unprotect(Convert.FromBase64String(EncryptedDevice), null, DataProtectionScope.CurrentUser);
        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(raw, Wire.Json);
            if (stored?.Server != ServiceOrigin.Authority || !stored.Device.IsValid(DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
                throw new InvalidDataException("Device no longer valid");
            return stored.Device with { Permissions = Permissions };
        }
        finally { CryptographicOperations.ZeroMemory(raw); }
#else
        return null;
#endif
    }

    public static bool SupportsStartup =>
#if WINDOWS
        true;
#else
        false;
#endif

#if WINDOWS
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static string Executable()
    {
        var path = Environment.ProcessPath ?? throw new InvalidOperationException();
        if (!string.Equals(Path.GetFileName(path), "Interaction.Desktop.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Run the packaged application");
        return path;
    }

    private static bool CheckStartup(RegistryKey? run)
    {
        object? value = run?.GetValue(Brand.Key, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value == null) return false;
        if (OwnStartup(value, Executable())) return true;
        throw new InvalidOperationException("The startup entry belongs to a different application or installation.");
    }
#endif

    internal static string StartupCommand(string path) => $"\"{path}\" --startup";
    internal static bool OwnStartup(object? value, string path) => value is string command &&
        (command.Equals(StartupCommand(path), StringComparison.OrdinalIgnoreCase) ||
         command.Equals($"\"{path}\"", StringComparison.OrdinalIgnoreCase));

    public static bool StartupEnabled()
    {
#if WINDOWS
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        return CheckStartup(run);
#else
        return false;
#endif
    }

    public static void SetStartup(bool enabled)
    {
#if WINDOWS
        var path = Executable();
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        bool ours = CheckStartup(run);
        if (enabled) run.SetValue(Brand.Key, StartupCommand(path), RegistryValueKind.String);
        else if (ours) run.DeleteValue(Brand.Key, false);
#else
        throw new PlatformNotSupportedException();
#endif
    }
}
