using System.Security.Cryptography;
using System.Text.Json;
using Interaction.Core;
using Interaction.Desktop.Platform;
using Xunit;

namespace Interaction.Windows.Tests;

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
            DateTimeOffset.UtcNow.ToUnixTimeSeconds() + seconds, ["message", "reaction"]);
    }

    [WindowsFact]
    public void ProtectionIsOptInAndTheSerializedProfileDoesNotContainTheBearer()
    {
        var prefs = new Preferences { Origin = "https://one.invalid", Permissions = ["message"] };
        Assert.Null(prefs.Restore());
        var device = Example();
        prefs.Remember(device);
        var saved = JsonSerializer.Serialize(prefs, Wire.Json);
        Assert.False(saved.Contains(device.Token, StringComparison.Ordinal));
        var loaded = JsonSerializer.Deserialize<Preferences>(saved, Wire.Json)!;
        var restored = loaded.Restore();
        Assert.NotNull(restored);
        Assert.True(restored.Token == device.Token);
        Assert.Equal(device.Id, restored.Id);
        Assert.Equal(new[] { "message" }, restored.Permissions);
        loaded.Remember(null);
        Assert.Null(loaded.EncryptedDevice);
        Assert.Null(loaded.Restore());
    }

    [WindowsFact]
    public void AChangedOriginOrInvalidStoredDeviceCannotSilentlyReconnect()
    {
        var prefs = new Preferences { Origin = "https://one.invalid" };
        prefs.Remember(Example());
        prefs.Origin = "https://two.invalid";
        Assert.Throws<InvalidDataException>(() => prefs.Restore());
        prefs.Origin = "https://one.invalid";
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
