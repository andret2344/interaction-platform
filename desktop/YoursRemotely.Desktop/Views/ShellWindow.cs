using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using YoursRemotely.Core;
using YoursRemotely.Desktop.Platform;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed partial class ShellWindow : Window
{
    private readonly AppHost _host;
    private readonly Design _ui;
    private readonly Preferences _prefs;
    private string _page = "home";
    private string _lastState = "";
    private string _lastPermissions = "";
    private ContentControl _notice = new();
    private ContentControl _status = new();
    private ContentControl _body = new();
    private ScrollViewer _scroll = new();
    private bool _inPanel;
    private ContentControl _toolbar = new();
    private string L(string en, string pl) => _prefs.L(en, pl);

    public ShellWindow(AppHost host)
    {
        _host = host;
        _ui = host.Ui;
        _prefs = host.Prefs;
        Title = Brand.Name;
        Icon = StatusTray.Icon("app");
        var saved = _prefs.MainWindow;
        FitWindow(this, 1080, 732);
        WindowStartupLocation = saved == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.Manual;
        if (saved != null) Place(this, saved);
        void Refit() => Dispatcher.UIThread.Post(() => RestoreBounds(this), DispatcherPriority.Loaded);
        bool ready = false;
        Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (!IsVisible) return;
            if (!ready && saved != null)
            {
                Place(this, saved);
                if (saved.Maximized) WindowState = WindowState.Maximized;
            }
            ready = true;
            RestoreBounds(this);
            RememberBounds();
        }, DispatcherPriority.Loaded);
        ScalingChanged += (_, _) => Refit();
        PositionChanged += (_, _) => { if (ready) RememberBounds(); };
        SizeChanged += (_, _) => { if (ready) RememberBounds(); };
        void OnDisplaysChanged(object? sender, EventArgs args) => Refit();
        Screens.Changed += OnDisplaysChanged;
        Closed += (_, _) => Screens.Changed -= OnDisplaysChanged;
        KeyDown += (_, args) =>
        {
            if (_inPanel && args.Key == Key.Escape && args.KeyModifiers == KeyModifiers.None)
            {
                Navigate(_page);
                args.Handled = true;
                return;
            }
            if (args.KeyModifiers != KeyModifiers.Control || !_host.Attached) return;
            if (args.Key == Key.P)
            {
                Navigate("permissions");
                args.Handled = true;
            }
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty || _host.Exiting) return;
            if (WindowState == WindowState.Minimized && _host.TrayAvailable)
                Dispatcher.UIThread.Post(HideInTray);
            else if (ready && WindowState != WindowState.Minimized)
                Dispatcher.UIThread.Post(RememberBounds, DispatcherPriority.Loaded);
        };
        Closing += (_, args) =>
        {
            if (_host.Exiting || args.CloseReason == WindowCloseReason.OSShutdown) return;
            args.Cancel = true;
            if (_prefs.CloseToTray && _host.TrayAvailable) HideInTray();
            else Dispatcher.UIThread.Post(_host.Quit);
        };
    }

    internal void RememberBounds()
    {
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        if (WindowState == WindowState.Maximized && _prefs.MainWindow is { } normal)
            _prefs.MainWindow = normal with { Maximized = true };
        else if (Placement(this) is { } placement) _prefs.MainWindow = placement;
    }

    private void HideInTray()
    {
        if (!_host.TrayAvailable || _host.Exiting) return;
        RememberBounds();
        _host.Save();
        Hide();
    }

    public void Navigate(string page)
    {
        _page = page;
        _host.Alert(null);
        Render();
    }

    private Dictionary<string, (string Title, string Icon)> Pages => new()
    {
        ["home"] = (L("Dashboard", "Pulpit"), "home"),
        ["play"] = (L("Playground", "Plac zabaw"), "play"),
        ["people"] = (L("People", "Kontakty"), "people"),
        ["links"] = (L("Links", "Linki"), "link"),
        ["activity"] = (L("Activity", "Aktywność"), "clock"),
        ["permissions"] = (L("Permissions", "Uprawnienia"), "permissions"),
        ["safety"] = (L("Safety Center", "Bezpieczeństwo"), "shield"),
        ["settings"] = (L("Settings", "Ustawienia"), "settings"),
    };

    public void Render()
    {
        _inPanel = false;
        if (!_host.Attached && _page is "people" or "links" or "activity" or "permissions") _page = "home";
        Background = _ui.Background;
        Foreground = _ui.Ink;
        _notice = new();
        _status = new();
        _body = new();
        _toolbar = new();
        var nav = Stack(5);
        var labels = new List<Control>();
        foreach (var (key, (name, glyph)) in Pages)
        {
            if (!_host.Attached && key is "people" or "links" or "activity" or "permissions") continue;
            var item = _ui.Button(name, () => Navigate(key), key == _page ? "accent" : "flat", glyph);
            item.HorizontalAlignment = HorizontalAlignment.Stretch;
            item.HorizontalContentAlignment = HorizontalAlignment.Left;
            item.Height = 44;
            if (item.Content is StackPanel row)
            {
                labels.Add(row.Children.Last());
                ToolTip.SetTip(item, key == "permissions" ? name + " (Ctrl+P)" : name);
            }
            nav.Children.Add(item);
        }

        var brand = Row(10, Logo(36), _ui.Title(Brand.Name.Replace(" ", "\n"), 15));
        brand.Margin = new Thickness(10, 4, 0, 0);
        var web = _ui.Button(L("Open web app", "Otwórz w sieci"), () => Web("/"), "flat", "arrow");
        var exit = _ui.Button(L("Exit application", "Zakończ aplikację"), _host.Quit, "soft");
        exit.HorizontalAlignment = HorizontalAlignment.Stretch;
        var navScroll = new ScrollViewer
        {
            Content = nav,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        var navContent = Rows("Auto,*,Auto", 30, brand, navScroll, Stack(10, web, exit));
        var aside = new Border
        {
            Background = _ui.Surface, BorderBrush = _ui.Line, BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(15, 22),
            Child = navContent,
        };
        var title = _ui.Title(Pages[_page].Title, 25);
        var heading = ResponsiveGrid("Auto,*", 15, 4, 400, title, _status);
        var header = ResponsiveColumns("*,Auto", 8, 504, heading, _toolbar);
        _scroll = new ScrollViewer
        {
            Content = _body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        var main = Rows("Auto,Auto,*", 12, header, _notice, _scroll);
        main.Margin = new Thickness(28, 24, 28, 20);
        var layout = Columns("212,*", 0, aside, main);
        bool? compact = null;
        layout.SizeChanged += (_, args) =>
        {
            var size = args.NewSize;
            bool narrow = size.Width < 980 || size.Height < 510;
            if (compact != narrow)
            {
                compact = narrow;
                layout.ColumnDefinitions[0].Width = new GridLength(narrow ? 74 : 212);
                aside.Padding = narrow ? new Thickness(8, 11) : new Thickness(15, 22);
                navContent.RowSpacing = narrow ? 12 : 30;
                brand.Children.Last().IsVisible = !narrow;
                foreach (var label in labels) label.IsVisible = !narrow;
                foreach (var item in nav.Children.Cast<Button>())
                {
                    item.HorizontalContentAlignment = narrow ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                    item.Height = narrow ? 38 : 44;
                }
                if (web.Content is StackPanel row) row.Children.Last().IsVisible = !narrow;
                ToolTip.SetTip(web, L("Open web app", "Otwórz w sieci"));
                web.HorizontalAlignment = HorizontalAlignment.Stretch;
                exit.Content = narrow ? L("Exit", "Wyjdź") : L("Exit application", "Zakończ aplikację");
                exit.Padding = narrow ? new Thickness(4) : new Thickness(15, 8);
                main.Margin = narrow ? new Thickness(16, 12) : new Thickness(28, 24, 28, 20);
                main.RowSpacing = narrow ? 6 : 12;
            }
            title.FontSize = narrow ? 19 : 25;
            _notice.MaxHeight = Math.Max(64, size.Height * 0.3);
        };
        Content = layout;
        FillBody();
        ShowNotice();
        _lastState = "";
        Refresh();
    }

    public void ShowNotice()
    {
        var notices = Stack(8);
        if (_waiting is { } preview && !_host.Attached)
        {
            notices.Children.Add(_ui.Card(Columns("*,Auto", 10, _ui.Text(
                L($"Invitation from @{preview.Handle}. Sign in or register to review it.",
                  $"Zaproszenie od @{preview.Handle}. Zaloguj się lub załóż konto, aby je zobaczyć.")),
                _ui.Button(L("Dismiss", "Zamknij"), () => { _waiting = null; ShowNotice(); }, "flat")), 12, _ui.Tint));
        }
        if (_host.SettingsUnsaved)
            notices.Children.Add(_ui.Card(_ui.Text(L("Settings could not be saved. Check your account and desktop permissions before restarting.",
                "Nie zapisano ustawień. Przed ponownym uruchomieniem sprawdź konto i uprawnienia komputera."), 13), 12, _ui.DangerSoft));
        if (_host.PendingSafety)
            notices.Children.Add(_ui.Card(_ui.Text(_host.Attached
                ? L("Local only. Waiting for the service to confirm. Check Safety Center in your browser before exiting.",
                    "Tylko lokalnie. Oczekiwanie na potwierdzenie serwera. Przed wyjściem sprawdź Bezpieczeństwo w przeglądarce.")
                : L("The last account change is unconfirmed. Check Safety Center in your browser.",
                    "Ostatnia zmiana na koncie nie jest potwierdzona. Sprawdź Bezpieczeństwo w przeglądarce."), 13), 12, _ui.DangerSoft));
        if (_host.Client?.Status == ConnectionStatus.ClockSkew)
            notices.Children.Add(_ui.Card(_ui.Text(_host.ClockAdvice, 13), 12, _ui.DangerSoft));
        if (_host.Client?.Status == ConnectionStatus.RestartRequired)
            notices.Children.Add(_ui.Card(_ui.Text(L(
                "This session reached its interaction limit. After any pending Stop is confirmed, choose Exit and reopen the app to receive again.",
                "Osiągnięto limit interakcji w tej sesji. Poczekaj na potwierdzenie ewentualnego zatrzymania, wybierz Zakończ i ponownie otwórz aplikację."), 13), 12, _ui.Tint));
        if (_host.Notice is { } message)
            notices.Children.Add(_ui.Card(Columns("*,Auto", 8, _ui.Text(message, 13),
                _ui.Button(L("Dismiss", "Zamknij"), () => _host.Alert(null), "flat")), 10, _ui.Tint));
        _notice.Content = notices.Children.Count == 0 ? null : new ScrollViewer
        {
            Content = notices,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
    }

    public void Refresh()
    {
        var permissions = $"{_host.Attached}|{_host.Client?.SavingPermissions}|{string.Join(',', _host.EffectivePermissions)}";
        var controls = _host.Controls;
        var key = $"{permissions}|{_host.Client?.Gate.ServerLabel}|{_host.Status}|{controls}|{_host.PendingSafety}|{_host.Availability.Current}|{string.Join(',', _host.ActiveWindows.Select(w => w.ActivityKey))}|{_host.Receipts.FirstOrDefault()}|{_host.Device?.Id}";
        if (_lastState == key) return;
        ShowNotice();
        _status.Content = _ui.Badge("●  " + _host.Status, _host.Connected && !_host.Paused ? _ui.Success : _ui.Muted, _ui.Soft);
        var pause = _ui.Button(controls.Paused ? L("Resume", "Wznów") : L("Pause", "Wstrzymaj"),
            () => _host.TogglePause(controls), controls.Paused ? "primary" : "soft", controls.Paused ? "play" : "pause");
        pause.IsEnabled = controls.PauseEnabled;
        _toolbar.Content = Row(8, pause,
            _ui.Button(L("Emergency stop", "Zatrzymaj wszystko"), _host.EmergencyStop, "stop", "stop"));
        if (_lastState != "" && !_inPanel && (_page == "safety" || (_page == "home" && _host.Device != null) ||
            (_page == "settings" && _host.Client?.Status == ConnectionStatus.Revoked) ||
            (_page == "permissions" && _lastPermissions != permissions))) FillBody();
        _lastPermissions = permissions;
        _lastState = key;
    }

    private void FillBody()
    {
        _inPanel = false;
        _body.Content = _page switch
        {
            "home" when _host.Device == null => Connect(),
            "home" => Dashboard(),
            "people" => AccountView(People),
            "links" => AccountView(ManageLinks),
            "activity" => AccountView(Activity),
            "permissions" => Permissions(),
            "safety" => Safety(),
            "settings" => Settings(),
            "play" => new Playground(_host).Build(),
            _ => throw new InvalidOperationException(),
        };
    }

    private void Web(string path) => _host.Run(async () =>
    {
        if (!await Launcher.LaunchUriAsync(ServiceOrigin.Web(path)))
            _host.Alert(L("Couldn’t open your browser.", "Nie udało się otworzyć przeglądarki."));
    });

    private bool _register;

    private Control Connect()
    {
        var register = _register;
        var handle = new TextBox { MaxLength = 32, PlaceholderText = L("Your handle", "Nazwa użytkownika") };
        var email = new TextBox { MaxLength = 254 };
        var password = new TextBox { PasswordChar = '●', MaxLength = 128,
            PlaceholderText = register ? L("At least 12 characters", "Co najmniej 12 znaków") : null };
        var action = register ? L("Create account", "Załóż konto") : L("Sign in", "Zaloguj się");
        Button submit = null!;
        submit = _ui.Button(action, () => _host.Run(async () =>
        {
            var username = handle.Text?.Trim() ?? "";
            var secret = password.Text ?? "";
            if (string.IsNullOrWhiteSpace(username) || secret.Length < (register ? 12 : 1))
            {
                _host.Alert(register ? L("Choose a handle and a password of at least 12 characters.",
                    "Wybierz nazwę użytkownika i hasło o długości co najmniej 12 znaków.") :
                    L("Fill in your sign-in details.", "Uzupełnij dane logowania."));
                return;
            }
            submit.IsEnabled = false;
            submit.Content = L("One moment…", "Chwileczkę…");
            password.Clear();
            try
            {
                await _host.Enroll(register, username, secret, register ? email.Text?.Trim() : null);
                if (_host.Attached) _register = false;
            }
            finally
            {
                submit.IsEnabled = true;
                submit.Content = action;
            }
        }), "primary");
        submit.IsDefault = true;
        submit.HorizontalAlignment = HorizontalAlignment.Stretch;
        var fields = Stack(12, _ui.Title(register ? L("Join ", "Dołącz do ") + Brand.Name :
            L("Welcome back", "Witaj ponownie"), 22));
        if (register) fields.Children.Add(_ui.Note(L("Use 3–32 letters (a–z), digits or underscores for your handle.",
            "Nazwa użytkownika może zawierać 3–32 litery (a–z), cyfry lub znaki podkreślenia.")));
        fields.Children.Add(_ui.Field(L("Handle", "Użytkownik"), handle));
        if (register) fields.Children.Add(_ui.Field(L("Recovery email (optional)", "E-mail do odzyskiwania konta (opcjonalnie)"), email));
        fields.Children.Add(_ui.Field(L("Password", "Hasło"), password));
        fields.Children.Add(submit);
        if (!register) fields.Children.Add(_ui.Button(L("Forgot password?", "Nie pamiętasz hasła?"), () =>
        {
            password.Clear();
            _host.Alert(null);
            _body.Content = Recovery();
        }, "flat"));
        fields.Children.Add(_ui.Button(register ? L("I already have an account", "Mam już konto") :
            L("Create an account", "Załóż konto"), () =>
        {
            password.Clear();
            _register = !register;
            _host.Alert(null);
            FillBody();
        }, "flat"));
        var login = _ui.Card(fields);
        login.VerticalAlignment = VerticalAlignment.Top;
        var welcome = Stack(19,
            _ui.Badge(L("Welcome", "Witaj")),
            _ui.Title(L("You choose what happens here.", "Ty decydujesz, co się dzieje."), 27),
            Feature("shield", L("You’re in control", "Masz kontrolę"),
                L("Your friends need your permission to send interactions. Emergency stop works offline.",
                  "Znajomi potrzebują Twojej zgody na wysyłanie interakcji. Zatrzymanie działa offline.")),
            Feature("desktop", L("Stays in your tray", "Działa w zasobniku"),
                _host.TrayAvailable ?
                    L("Close the window to stay connected. Choose Exit in the tray to quit.",
                      "Zamknij okno, aby utrzymać połączenie. Wybierz Zakończ w zasobniku, aby wyjść.") :
                    L("No tray detected. Closing will exit this app.", "Nie wykryto zasobnika. Zamknięcie zakończy aplikację.")),
            _ui.Button(L("Try Playground offline", "Wypróbuj offline"), () => Navigate("play"), "accent", "play"),
            _ui.Button(L("Polski", "English"), () => { _prefs.Locale = L("pl", "en"); _host.RefreshAppearance(); }, "flat"));
        welcome.Margin = new Thickness(6, 14, 14, 0);
        return ResponsiveColumns("0.92*,1.12*", 20, 650, welcome, login);
    }

    private Control Feature(string glyph, string title, string description)
    {
        var icon = _ui.Card(_ui.Icon(glyph), 11, _ui.Tint);
        icon.VerticalAlignment = VerticalAlignment.Top;
        return Columns("Auto,*", 14, icon, Stack(5, _ui.Title(title, 15), _ui.Note(description)));
    }

    private Control AvailabilityPicker()
    {
        var current = _host.Availability;
        var controls = _host.Controls;
        var choices = AvailabilityMenu.Choices.Values.ToArray();
        var picker = new ComboBox
        {
            ItemsSource = choices.Select(current.Label).ToArray(),
            SelectedIndex = Array.IndexOf(choices, current.Current),
            IsEnabled = _host.Attached,
        };
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex < 0 || !picker.IsAttachedToVisualTree()) return;
            var value = choices[picker.SelectedIndex];
            if (value == current.Current) return;
            picker.SelectedIndex = Array.IndexOf(choices, current.Current);
            _host.SetAvailability(value, controls);
        };
        return _ui.Field(L("Availability", "Dostępność"), picker);
    }

}
