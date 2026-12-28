#if WINDOWS
using Avalonia.Platform;
using Avalonia.Threading;
using Forms = System.Windows.Forms;
using Icon = System.Drawing.Icon;

namespace YoursRemotely.Desktop.Platform;

/// <summary>Windows shell balloons and a true double click share one notification-area icon.</summary>
internal sealed class WindowsTray : IStatusTray
{
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.NotifyIcon _icon = new();
    private readonly WindowsNotificationArea _area = new();
    private readonly Dictionary<string, Icon> _icons = new();
    private readonly Dictionary<TrayAction, Forms.ToolStripMenuItem> _items = new();
    private readonly Forms.ToolStripMenuItem _status = new() { Enabled = false };
    private readonly Forms.ToolStripMenuItem _availability = new();
    private TrayState? _state;
    public bool Available => _icon.Visible && _area.Registered();

    public void RestoreRegistration()
    {
        // A taskbar restart normally triggers WinForms' TaskbarCreated handler. Also
        // recover a lost registration when Explorer remains running. Never hide again here.
        if (!_icon.Visible || _area.Registered()) return;
        _icon.Visible = false;
        _icon.Visible = true;
    }

    public WindowsTray(Action<TrayAction, SafetyControls?> dispatch)
    {
        void Dispatch(TrayAction action)
        {
            var displayed = _state?.Controls;
            Dispatcher.UIThread.Post(() => dispatch(action, displayed));
        }
        foreach (var action in Enum.GetValues<TrayAction>())
        {
            var item = new Forms.ToolStripMenuItem();
            item.Click += (_, _) => Dispatch(action);
            _items[action] = item;
            if (AvailabilityMenu.Choices.ContainsKey(action))
            {
                _availability.DropDownItems.Add(item);
                continue;
            }
            if (action is TrayAction.Pause or TrayAction.Settings) _menu.Items.Add(new Forms.ToolStripSeparator());
            _menu.Items.Add(item);
            if (action == TrayAction.Open)
            {
                _menu.Items.Add(_status);
                _menu.Items.Add(_availability);
            }
        }
        _icon.ContextMenuStrip = _menu;
        _icon.DoubleClick += (_, _) => Dispatch(TrayAction.Open);
        _icon.BalloonTipClicked += (_, _) => Dispatch(TrayAction.Open);
        foreach (var name in new[] { "offline", "ready", "paused", "active" })
        {
            using var stream = AssetLoader.Open(Brand.Asset(name + ".ico"));
            using var original = new Icon(stream, 32, 32);
            _icons[name] = (Icon)original.Clone();
        }
        _icon.Icon = _icons["offline"];
        _icon.Text = Brand.Name;
        _icon.Visible = true;
    }

    public void Update(TrayState state)
    {
        if (_state == state) return;
        _state = state;
        _icon.Icon = _icons[state.Icon];
        _icon.Text = Brand.Name + " · " + state.Status;
        _status.Text = state.Status;
        _availability.Text = state.Availability.Header;
        _availability.Enabled = state.Controls.Attached;
        foreach (var (action, value) in AvailabilityMenu.Choices)
        {
            _items[action].Text = state.Availability.Label(value);
            _items[action].Checked = state.Availability.Current == value;
            _items[action].Enabled = !Core.AvailabilityState.Allows(value) || state.Controls.CanResume;
        }
        _items[TrayAction.Open].Text = state.Open;
        _items[TrayAction.Pause].Text = state.Pause;
        _items[TrayAction.Pause].Enabled = state.Controls.PauseEnabled;
        _items[TrayAction.Links].Text = state.Links;
        _items[TrayAction.Links].Enabled = state.Controls.LinksEnabled;
        _items[TrayAction.Stop].Text = state.Stop;
        _items[TrayAction.Settings].Text = state.Settings;
        _items[TrayAction.Exit].Text = state.Exit;
    }

    public void Notify(string title, string text)
    {
        if (Available) _icon.ShowBalloonTip(4000, title, text, Forms.ToolTipIcon.Info);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        foreach (var icon in _icons.Values) icon.Dispose();
    }
}
#endif
