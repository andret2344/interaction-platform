using Avalonia.Controls;
using Avalonia.Platform;

namespace YoursRemotely.Desktop.Platform;

internal enum TrayAction { Open, Online, Away, Quiet, Offline, Pause, Links, Stop, Settings, Exit }

internal sealed record AvailabilityMenu(string Current, string Locale)
{
    public static readonly Dictionary<TrayAction, string> Choices = new()
    {
        [TrayAction.Online] = "online", [TrayAction.Away] = "away",
        [TrayAction.Quiet] = "dnd", [TrayAction.Offline] = "offline"
    };
    public string Label(string value) => value switch
    {
        "online" => "Online",
        "away" => Locale == "pl" ? "Zaraz wracam" : "Away",
        "dnd" => Locale == "pl" ? "Nie przeszkadzać" : "Do not disturb",
        _ => "Offline"
    };
    public string Header => (Locale == "pl" ? "Dostępność · " : "Availability · ") + Label(Current);
}

// Capture the choice shown to the person. A delayed Pause click must never become Resume.
internal readonly record struct SafetyControls(bool Paused, bool LinksOff, bool Attached, bool CanResume,
    string? Generation, long Revision)
{
    public bool PauseEnabled => !Paused || !Attached || CanResume;
    public bool LinksEnabled => Attached && (!LinksOff || CanResume);
}

internal sealed record TrayState(string Icon, string Status, string Open, string Pause, string Links,
    string Stop, string Settings, string Exit, SafetyControls Controls, AvailabilityMenu Availability);

internal interface IStatusTray : IDisposable
{
    bool Available { get; }
    void RestoreRegistration() { }
    void Update(TrayState state);
    void Notify(string title, string text);
}

internal static class StatusTray
{
    public static IStatusTray Create(Action<TrayAction, SafetyControls?> dispatch)
    {
#if WINDOWS
        return new WindowsTray(dispatch);
#else
        return new AvaloniaTray(dispatch);
#endif
    }

    public static WindowIcon Icon(string name)
    {
        using var stream = AssetLoader.Open(Brand.Asset(name + ".png"));
        return new WindowIcon(stream);
    }
}

#if !WINDOWS
internal sealed class AvaloniaTray : IStatusTray
{
    private readonly TrayIcon _icon = new();
    private readonly Action<TrayAction, SafetyControls?> _dispatch;
    private readonly NativeMenuItem _open;
    private readonly NativeMenuItem _status = new() { IsEnabled = false };
    private readonly NativeMenuItem _pause;
    private readonly NativeMenuItem _links;
    private readonly NativeMenuItem _availability = new() { Menu = new NativeMenu() };
    private readonly Dictionary<string, NativeMenuItem> _modes = new();
    private readonly NativeMenuItem _stop;
    private readonly NativeMenuItem _settings;
    private readonly NativeMenuItem _exit;
    private TrayState? _state;
    public bool Available => OperatingSystem.IsLinux() && LinuxDesktop.HasNotificationArea();

    public AvaloniaTray(Action<TrayAction, SafetyControls?> dispatch)
    {
        _dispatch = dispatch;
        _open = Item(TrayAction.Open);
        _pause = Item(TrayAction.Pause);
        _links = Item(TrayAction.Links);
        _stop = Item(TrayAction.Stop);
        _settings = Item(TrayAction.Settings);
        _exit = Item(TrayAction.Exit);
        foreach (var (action, value) in AvailabilityMenu.Choices)
        {
            var item = Item(action);
            _modes.Add(value, item);
            _availability.Menu!.Add(item);
        }
        _icon.Menu = new NativeMenu
        {
            _open, _status, _availability, new NativeMenuItemSeparator(), _pause, _links, _stop,
            new NativeMenuItemSeparator(), _settings, _exit,
        };
        _icon.Icon = StatusTray.Icon("offline");
        _icon.ToolTipText = Brand.Name;
        _icon.Clicked += (_, _) => dispatch(TrayAction.Open, null);
        _icon.IsVisible = true;
        TrayIcon.SetIcons(Avalonia.Application.Current!, new TrayIcons { _icon });
    }

    private NativeMenuItem Item(TrayAction action)
    {
        var item = new NativeMenuItem();
        item.Click += (_, _) => _dispatch(action, _state?.Controls);
        return item;
    }

    public void Update(TrayState state)
    {
        if (_state == state) return;
        if (_state?.Icon != state.Icon) _icon.Icon = StatusTray.Icon(state.Icon);
        _state = state;
        _icon.ToolTipText = Brand.Name + " · " + state.Status;
        _open.Header = state.Open;
        _status.Header = state.Status;
        _availability.Header = state.Availability.Header;
        _availability.IsEnabled = state.Controls.Attached;
        foreach (var (value, item) in _modes)
        {
            item.Header = state.Availability.Label(value);
            item.IsEnabled = !Core.AvailabilityState.Allows(value) || state.Controls.CanResume;
        }
        _pause.Header = state.Pause;
        _pause.IsEnabled = state.Controls.PauseEnabled;
        _links.Header = state.Links;
        _links.IsEnabled = state.Controls.LinksEnabled;
        _stop.Header = state.Stop;
        _settings.Header = state.Settings;
        _exit.Header = state.Exit;
    }

    public void Notify(string title, string text)
    {
        if (OperatingSystem.IsLinux()) LinuxDesktop.Notify(title, text);
    }

    public void Dispose()
    {
        _icon.IsVisible = false;
        TrayIcon.SetIcons(Avalonia.Application.Current!, null);
        _icon.Dispose();
    }
}
#endif
