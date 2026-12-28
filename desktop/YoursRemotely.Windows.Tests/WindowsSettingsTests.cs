using System.Security.Cryptography;
using System.Text.Json;
using YoursRemotely.Core;
using YoursRemotely.Desktop.Platform;
using Xunit;

namespace YoursRemotely.Windows.Tests;

internal sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "Requires Windows credential or file sharing APIs";
    }
}

public sealed class WindowsSettingsTests
{
    private static Enrollment Example(long seconds = 3600)
    {
        var encoded = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return new Enrollment(Guid.NewGuid().ToString("N"), "Test desktop", "d_" + encoded,
            DateTimeOffset.UtcNow.ToUnixTimeSeconds() + seconds, ["message", "reaction"], "a_" + encoded);
    }

    [WindowsFact]
    public void SerializedProfileContainsNeitherBearerNorAnEditableOrigin()
    {
        var prefs = new Preferences { Permissions = ["message"] };
        Assert.Null(prefs.Restore());
        var device = Example();
        prefs.Remember(device);
        var saved = JsonSerializer.Serialize(prefs, Wire.Json);
        Assert.False(saved.Contains(device.Token, StringComparison.Ordinal));
        Assert.False(saved.Contains(device.AccountToken, StringComparison.Ordinal));
        Assert.DoesNotContain("origin", saved, StringComparison.OrdinalIgnoreCase);
        var loaded = JsonSerializer.Deserialize<Preferences>(saved, Wire.Json)!;
        var restored = loaded.Restore();
        Assert.NotNull(restored);
        Assert.True(restored.Token == device.Token);
        Assert.True(restored.AccountToken == device.AccountToken);
        Assert.Equal(device.Id, restored.Id);
        Assert.Equal(new[] { "message" }, restored.Permissions);
        loaded.Remember(null);
        Assert.Null(loaded.EncryptedDevice);
        Assert.Null(loaded.Restore());
    }

    [WindowsFact]
    public void AChangedOriginOrInvalidStoredDeviceCannotSilentlyReconnect()
    {
        var prefs = new Preferences();
        var foreign = JsonSerializer.SerializeToUtf8Bytes(new { server = "https://other.invalid", device = Example() }, Wire.Json);
        prefs.EncryptedDevice = Convert.ToBase64String(ProtectedData.Protect(foreign, null, DataProtectionScope.CurrentUser));
        Assert.Throws<InvalidDataException>(() => prefs.Restore());
        prefs.Remember(Example(-10));
        Assert.Throws<InvalidDataException>(() => prefs.Restore());
        prefs.Remember(Example() with { Token = "invalid" });
        Assert.Throws<InvalidDataException>(() => prefs.Restore());
    }

    [WindowsFact]
    public void UnreadableStorageFailsBeforeAnyNetworkCall()
    {
        var prefs = new Preferences { EncryptedDevice = "not-base64" };
        Assert.Throws<FormatException>(() => prefs.Restore());
        prefs.EncryptedDevice = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        Assert.Throws<CryptographicException>(() => prefs.Restore());
    }
}
