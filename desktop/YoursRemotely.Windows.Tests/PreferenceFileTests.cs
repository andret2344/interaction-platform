using System.Text.Json.Nodes;
using YoursRemotely.Core;
using YoursRemotely.Desktop.Platform;
using Xunit;

namespace YoursRemotely.Windows.Tests;

// Every test owns a fresh folder. No user's local application data is opened.
public sealed class PreferenceFileTests : IDisposable
{
    private readonly DirectoryInfo _profile = Directory.CreateTempSubdirectory("yours-remotely-settings-");
    private string PathName => Path.Combine(_profile.FullName, "preferences.json");

    public void Dispose() => _profile.Delete(recursive: true);

    [Fact]
    public void StartupMatchesOnlyTheOwnedQuotedTarget()
    {
        const string exe = @"C:\Example Path\YoursRemotely.Desktop.exe";
        string command = Preferences.StartupCommand(exe);
        Assert.Equal($"\"{exe}\" --startup", command);
        Assert.True(Preferences.OwnStartup(command, exe.ToUpperInvariant()));
        Assert.True(Preferences.OwnStartup($"\"{exe}\"", exe));
        Assert.False(Preferences.OwnStartup(null, exe));
        Assert.False(Preferences.OwnStartup(command + " --other", exe));
        Assert.False(Preferences.OwnStartup(command, @"C:\Other\YoursRemotely.Desktop.exe"));
        Assert.False(Preferences.OwnStartup(exe + " --startup", exe));
        Assert.False(Preferences.OwnStartup(1, exe));
    }

    [Fact]
    public void FirstStartIsVisibleWithoutAutomaticAccess()
    {
        var first = Preferences.LoadFrom(_profile.FullName, out var failed);
        Assert.False(failed);
        Assert.False(first.StartMinimized);
        Assert.Equal("system", first.Appearance);
        Assert.Equal("off", first.StopShortcut);
        Assert.Null(first.EncryptedDevice);
        Assert.Empty(first.Permissions);
    }

    [Theory]
    [InlineData("F8")]
    [InlineData("F9")]
    [InlineData("F10")]
    public void ShortcutPersistsWithoutRelaxingSafety(string key)
    {
        var current = new Preferences { StopShortcut = key, Safety = new LocalSafety(true, true) };
        Assert.True(current.SaveTo(_profile.FullName));
        var loaded = Preferences.LoadFrom(_profile.FullName, out var failed);
        Assert.False(failed);
        Assert.Equal(key, loaded.StopShortcut);
        Assert.Equal(current.Safety, loaded.Safety);
    }

    [Fact]
    public void NotificationChoicesAreIndependentOfDevicePermissionsAndSafety()
    {
        var current = new Preferences { Permissions = ["message", "reaction"], Safety = new LocalSafety(true, true) };
        Assert.True(current.NotifyFor("reaction"));
        current.MutedKinds.Add("reaction");
        Assert.True(current.SaveTo(_profile.FullName));
        var loaded = Preferences.LoadFrom(_profile.FullName, out var failed);
        Assert.False(failed);
        Assert.True(loaded.NotifyFor("message"));
        Assert.False(loaded.NotifyFor("reaction"));
        loaded.Notifications = false;
        Assert.False(loaded.NotifyFor("message"));
        Assert.Equal(current.Permissions, loaded.Permissions);
        Assert.Equal(current.Safety, loaded.Safety);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("""{"safety":{"paused":true,"linksOff":true,"pendingStop":true}}""")]
    public void InterruptedWriteCannotRestoreOldAutomaticAccess(string partial)
    {
        var previous = new Preferences
        {
            Permissions = ["message"], EncryptedDevice = "synthetic", StartMinimized = true,
        };
        Assert.True(previous.SaveTo(_profile.FullName));
        File.WriteAllText(PathName + ".new", partial);
        var recovered = Preferences.LoadFrom(_profile.FullName, out var failed);
        Assert.True(failed);
        Assert.True(recovered.Safety.Paused && recovered.Safety.LinksOff);
        Assert.False(recovered.StartMinimized);
        Assert.Empty(recovered.Permissions);
        Assert.Null(recovered.EncryptedDevice);
        Assert.True(recovered.SaveTo(_profile.FullName));
        Assert.False(File.Exists(PathName + ".new"));
        var next = Preferences.LoadFrom(_profile.FullName, out failed);
        Assert.False(failed);
        Assert.Equal(recovered.Safety, next.Safety);
    }

    [Theory]
    [InlineData("""{"safety":null}""")]
    [InlineData("""{"stopShortcut":"F12"}""")]
    [InlineData("""{"stopShortcut":"A"}""")]
    [InlineData("""{"safety":{"pendingStop":true}}""")]
    [InlineData("""{"safety":{"pendingPause":true,"paused":false}}""")]
    [InlineData("""{"safety":{"pendingSuspend":true,"linksOff":false}}""")]
    [InlineData("""{"permissions":[null]}""")]
    [InlineData("""{"permissions":["message","message"]}""")]
    public void MalformedPreferenceCannotReduceLocalSafety(string invalid)
    {
        // Use a complete profile so a missing field cannot mask a broken validation rule.
        Assert.True(new Preferences().SaveTo(_profile.FullName));
        var stored = JsonNode.Parse(File.ReadAllText(PathName))!.AsObject();
        foreach (var (key, value) in JsonNode.Parse(invalid)!.AsObject())
        {
            if (key == "safety" && value is JsonObject fields)
            {
                foreach (var field in fields) stored["safety"]![field.Key] = field.Value?.DeepClone();
            }
            else stored[key] = value?.DeepClone();
        }
        File.WriteAllText(PathName, stored.ToJsonString());
        var recovered = Preferences.LoadFrom(_profile.FullName, out var failed);
        Assert.True(failed);
        Assert.True(recovered.Safety.Paused && recovered.Safety.LinksOff);
        Assert.Empty(recovered.Permissions);
        Assert.Null(recovered.EncryptedDevice);
    }

    [Theory]
    [InlineData("safety")]
    [InlineData("safety.paused")]
    [InlineData("safety.linksOff")]
    [InlineData("safety.pendingStop")]
    [InlineData("safety.pendingPause")]
    [InlineData("safety.pendingSuspend")]
    [InlineData("safety.availability")]
    [InlineData("safety.pendingAvailability")]
    [InlineData("permissions")]
    [InlineData("rememberSignIn")]
    public void IncompletePolicyCannotRestoreAnUnattendedReceiver(string field)
    {
        var prefs = new Preferences
        {
            EncryptedDevice = "synthetic", Permissions = ["message"], StartMinimized = true,
            Safety = new LocalSafety(true, true, PendingStop: true, Availability: "dnd"),
        };
        Assert.True(prefs.SaveTo(_profile.FullName));
        var stored = JsonNode.Parse(File.ReadAllText(PathName))!.AsObject();
        var path = field.Split('.');
        var section = path.Length == 1 ? stored : stored[path[0]]!.AsObject();
        Assert.True(section.Remove(path[^1]));
        File.WriteAllText(PathName, stored.ToJsonString());
        var recovered = Preferences.LoadFrom(_profile.FullName, out var failed);
        Assert.True(failed && recovered.Safety.Paused && recovered.Safety.LinksOff);
        Assert.Empty(recovered.Permissions);
        Assert.Null(recovered.EncryptedDevice);
        Assert.False(recovered.StartMinimized);
    }

    [Fact]
    public void RememberOptOutWinsOverAnyResidualCredential()
    {
        var prefs = new Preferences { EncryptedDevice = "synthetic", RememberSignIn = false, Safety = new(true, true) };
        Assert.Null(prefs.Restore());
        Assert.True(prefs.SaveTo(_profile.FullName));
        var loaded = Preferences.LoadFrom(_profile.FullName, out var failed);
        Assert.False(failed);
        Assert.False(loaded.RememberSignIn);
        Assert.Null(loaded.EncryptedDevice);
        Assert.Equal(prefs.Safety, loaded.Safety);
    }

    [WindowsFact]
    public void RetryAfterSharingViolationPreservesThePendingStop()
    {
        var prefs = new Preferences();
        Assert.True(prefs.SaveTo(_profile.FullName));
        prefs.Safety = new LocalSafety(true, true, PendingStop: true);
        using (File.Open(PathName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Assert.False(prefs.SaveTo(_profile.FullName));
            var safe = Preferences.LoadFrom(_profile.FullName, out var incomplete);
            Assert.True(incomplete && safe.Safety.Paused && safe.Safety.LinksOff);
        }
        Assert.True(prefs.SaveTo(_profile.FullName));
        var stored = Preferences.LoadFrom(_profile.FullName, out var failed);
        Assert.False(failed);
        Assert.Equal(prefs.Safety, stored.Safety);
    }

    [Fact]
    public void IncompleteFirstSaveIsDifferentFromANewInstallation()
    {
        File.WriteAllText(PathName + ".new", "{");
        var recovered = Preferences.LoadFrom(_profile.FullName, out var failed);
        Assert.True(failed && recovered.Safety.Paused && recovered.Safety.LinksOff);
        Assert.False(recovered.StartMinimized);
    }
}
