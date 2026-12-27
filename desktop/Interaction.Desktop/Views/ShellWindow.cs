using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Interaction.Core;
using Interaction.Desktop.Platform;
using static Interaction.Desktop.Views.Design;

namespace Interaction.Desktop.Views;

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
    private ContentControl _toolbar = new();
    private string L(string en, string pl) => _prefs.L(en, pl);

    public ShellWindow(AppHost host)
    {
        _host = host;
        _ui = host.Ui;
        _prefs = host.Prefs;
        Title = Brand.Name;
        Icon = StatusTray.Icon("app");
        MinWidth = 510;
        MinHeight = 280;
        FitWindow(this, 1080, 732);
        ScalingChanged += (_, _) =>
        {
            if (IsVisible && WindowState == WindowState.Normal) FitWindow(this, Width, Height);
        };
        bool opened = false;
        Opened += (_, _) =>
        {
            if (opened) RestoreBounds(this);
            opened = true;
        };
        void OnDisplaysChanged(object? sender, EventArgs args) => RestoreBounds(this);
        Screens.Changed += OnDisplaysChanged;
        Closed += (_, _) => Screens.Changed -= OnDisplaysChanged;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty && WindowState == WindowState.Minimized && !_host.Exiting && _host.TrayAvailable)
                Dispatcher.UIThread.Post(HideInTray);
        };
        Closing += (_, args) =>
        {
            if (_host.Exiting || args.CloseReason == WindowCloseReason.OSShutdown) return;
            args.Cancel = true;
            if (_prefs.CloseToTray && _host.TrayAvailable) HideInTray();
            else Dispatcher.UIThread.Post(_host.Quit);
        };
    }

    private void HideInTray()
    {
        if (!_host.TrayAvailable || _host.Exiting) return;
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
        ["permissions"] = (L("Permissions", "Uprawnienia"), "permissions"),
        ["safety"] = (L("Safety Center", "Bezpieczeństwo"), "shield"),
        ["settings"] = (L("Settings", "Ustawienia"), "settings"),
    };

    public void Render()
    {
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
            var item = _ui.Button(name, () => Navigate(key), key == _page ? "accent" : "flat", glyph);
            item.HorizontalAlignment = HorizontalAlignment.Stretch;
            item.HorizontalContentAlignment = HorizontalAlignment.Left;
            item.Height = 44;
            if (item.Content is StackPanel row)
            {
                labels.Add(row.Children.Last());
                ToolTip.SetTip(item, name);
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
        var scroll = new ScrollViewer
        {
            Content = _body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        var main = Rows("Auto,Auto,*", 12, header, _notice, scroll);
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
        if (_host.SettingsUnsaved)
            notices.Children.Add(_ui.Card(_ui.Text(L("Settings could not be saved. Check your account and desktop permissions before restarting.",
                "Nie zapisano ustawień. Przed ponownym uruchomieniem sprawdź konto i uprawnienia komputera."), 13), 12, _ui.DangerSoft));
        if (_host.PendingSafety)
            notices.Children.Add(_ui.Card(_ui.Text(_host.Attached
                ? L("Local only. Waiting for the service to confirm. Check Safety Center in your browser before exiting.",
                    "Tylko lokalnie. Oczekiwanie na potwierdzenie serwera. Przed wyjściem sprawdź Bezpieczeństwo w przeglądarce.")
                : L("The last account change is unconfirmed. Check Safety Center in your browser.",
                    "Ostatnia zmiana na koncie nie jest potwierdzona. Sprawdź Bezpieczeństwo w przeglądarce."), 13), 12, _ui.DangerSoft));
        if (_host.Client?.Status == ConnectionStatus.RestartRequired)
            notices.Children.Add(_ui.Card(_ui.Text(L(
                "This session reached its invitation limit. After any pending Stop is confirmed, choose Exit and reopen the app to receive again.",
                "Osiągnięto limit zaproszeń w tej sesji. Poczekaj na potwierdzenie ewentualnego zatrzymania, wybierz Zakończ i ponownie otwórz aplikację."), 13), 12, _ui.Tint));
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
        var key = $"{permissions}|{_host.Client?.Gate.ServerLabel}|{_host.Status}|{controls}|{_host.PendingSafety}|{string.Join(',', _host.ActiveWindows.Select(w => w.ActivityKey))}|{_host.Receipts.FirstOrDefault()}|{_host.Device?.Id}";
        if (_lastState == key) return;
        ShowNotice();
        _status.Content = _ui.Badge("●  " + _host.Status, _host.Connected && !_host.Paused ? _ui.Success : _ui.Muted, _ui.Soft);
        var pause = _ui.Button(controls.Paused ? L("Resume", "Wznów") : L("Pause", "Wstrzymaj"),
            () => _host.TogglePause(controls), controls.Paused ? "primary" : "soft", controls.Paused ? "play" : "pause");
        pause.IsEnabled = controls.PauseEnabled;
        _toolbar.Content = Row(8, pause,
            _ui.Button(L("Emergency stop", "Zatrzymaj wszystko"), _host.EmergencyStop, "stop", "stop"));
        if (_lastState != "" && (_page == "safety" || (_page == "home" && _host.Device != null) ||
            (_page == "settings" && _host.Client?.Status == ConnectionStatus.Revoked) ||
            (_page == "permissions" && _lastPermissions != permissions))) FillBody();
        _lastPermissions = permissions;
        _lastState = key;
    }

    private void FillBody()
    {
        _body.Content = _page switch
        {
            "home" when _host.Device == null => Connect(),
            "home" => Dashboard(),
            "permissions" => Permissions(),
            "safety" => Safety(),
            "settings" => Settings(),
            "play" => new Playground(_host).Build(),
            _ => throw new InvalidOperationException(),
        };
    }

    private void Web(string path, string? server = null) => _host.Run(async () =>
    {
        var root = DeviceApi.Origin(server ?? _prefs.Origin);
        if (!await Launcher.LaunchUriAsync(new Uri(root, path)))
            _host.Alert(L("Open the server address in your browser.", "Otwórz adres serwera w przeglądarce."));
    });

    private Control Connect()
    {
        var address = new TextBox { Text = _prefs.Origin, MaxLength = 200 };
        var name = new TextBox { Text = L("My desktop", "Mój komputer"), MaxLength = 60 };
        var handle = new TextBox { PlaceholderText = L("Your handle", "Nazwa użytkownika"), MaxLength = 32 };
        var password = new TextBox { PasswordChar = '●', MaxLength = 128 };
        var messages = _ui.Check(L("Messages", "Wiadomości"), false);
        var reactions = _ui.Check(L("Reactions", "Reakcje"), false);
        var remember = _ui.Check(L("Remember on this PC", "Zapamiętaj na tym komputerze"), false);
        remember.IsVisible = Preferences.SupportsStartup;
        Button submit = null!;
        submit = _ui.Button(L("Connect desktop", "Połącz komputer"), () => _host.Run(async () =>
        {
            submit.IsEnabled = false;
            submit.Content = L("Connecting…", "Łączenie…");
            var allowed = new List<string>();
            if (messages.IsChecked == true) allowed.Add("message");
            if (reactions.IsChecked == true) allowed.Add("reaction");
            var secret = password.Text ?? "";
            password.Clear();
            try
            {
                await _host.Enroll(address.Text?.Trim() ?? "", handle.Text?.Trim() ?? "", secret, name.Text?.Trim() ?? "",
                    allowed.ToArray(), remember.IsChecked == true);
            }
            finally
            {
                submit.IsEnabled = true;
                submit.Content = L("Connect desktop", "Połącz komputer");
            }
        }), "primary");
        submit.IsDefault = true;
        submit.HorizontalAlignment = HorizontalAlignment.Stretch;
        var login = _ui.Card(Stack(12,
            _ui.Title(L("Connect this computer", "Połącz ten komputer"), 20),
            _ui.Field(L("Server address", "Adres serwera"), address),
            Columns("*,*", 10, _ui.Field(L("Handle", "Użytkownik"), handle), _ui.Field(L("Password", "Hasło"), password)),
            _ui.Field(L("Device name", "Nazwa urządzenia"), name),
            Stack(3, _ui.Text(L("Allow on this computer", "Zezwól na tym komputerze"), 13, _ui.Ink, FontWeight.SemiBold),
                Row(15, messages, reactions),
                _ui.Note(L("Start with none or pick a few. Change all 13 in Permissions.",
                    "Możesz nie wybierać nic. Wszystkie 13 opcji znajdziesz w Uprawnieniach."))),
            remember, submit, _ui.Button(L("Create an account in your browser", "Załóż konto w przeglądarce"),
                () => Web("/register", address.Text?.Trim()), "flat", "arrow")));
        login.VerticalAlignment = VerticalAlignment.Top;
        var welcome = Stack(19,
            _ui.Badge(L("Welcome", "Witaj")),
            _ui.Title(L("You choose what happens here.", "Ty decydujesz, co się dzieje."), 27),
            Feature("shield", L("Every request is optional", "Każda prośba jest dobrowolna"),
                L("Approve or decline each invitation. Emergency stop works offline.", "Przyjmuj lub odrzucaj zaproszenia. Zatrzymanie działa offline.")),
            Feature("desktop", L("Stays in your tray", "Działa w zasobniku"),
                _host.TrayAvailable ?
                    L("Minimize or close to keep receiving. Open the tray icon to return. Choose Exit to quit. Change this in Settings.",
                      "Zminimalizuj lub zamknij, aby nadal odbierać. Wróć ikoną w zasobniku. Wybierz Zakończ, aby wyjść. Zmień to w Ustawieniach.") :
                    L("No tray detected. Closing will exit this app.", "Nie wykryto zasobnika. Zamknięcie zakończy aplikację.")),
            _ui.Button(L("Try Playground offline", "Wypróbuj offline"), () => Navigate("play"), "primary", "play"),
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

    private Control Dashboard()
    {
        var device = _host.Device!;
        var primary = _host.Client?.Status == ConnectionStatus.Revoked
            ? _ui.Button(L("Reconnect", "Połącz ponownie"), () => _host.Run(() => _host.Disconnect(false)), "primary")
            : _ui.Button(L("Manage Open Links", "Zarządzaj linkami"), () => Web("/links"), "primary", "link");
        var hero = _ui.Card(Stack(13,
            _ui.Text(L("THIS COMPUTER", "TEN KOMPUTER"), 11, _ui.Accent, FontWeight.Bold),
            _ui.Title(_host.Client?.Gate.ServerLabel ?? device.Label, 28),
            _ui.Text(_host.Paused
                ? L("New invitations are paused.", "Nowe zaproszenia są wstrzymane.")
                : L("Only approved requests can run. Choose what to allow or try an interaction locally.",
                    "Działają tylko zaakceptowane prośby. Wybierz uprawnienia lub wypróbuj interakcję lokalnie.")),
            ResponsiveColumns("Auto,Auto", 10, 372, primary, _ui.Button(L("Playground", "Plac zabaw"), () => Navigate("play"), "soft", "play"))), 25, _ui.Tint);
        var permissions = _ui.Card(Stack(9, _ui.Title(L("Allowed interactions", "Dozwolone interakcje"), 16),
            _ui.Note(L($"{_host.EffectivePermissions.Length} of 13 allowed locally", $"Lokalnie dozwolone: {_host.EffectivePermissions.Length} z 13")),
            _ui.Button(L("Review permissions", "Sprawdź uprawnienia"), () => Navigate("permissions"), "soft", "permissions")));
        var sessions = _ui.Card(Stack(9, _ui.Title(L("Current activity", "Bieżąca aktywność"), 16),
            _ui.Note(_host.Active > 0 ? L($"Active windows: {_host.Active}", $"Aktywne okna: {_host.Active}") : L("No active interactions", "Brak aktywnych interakcji")),
            _host.Active > 0 ? _ui.Button(L("Review activity", "Sprawdź aktywność"), _host.BringForward, "accent")
                : _ui.Button(L("Safety Center", "Bezpieczeństwo"), () => Navigate("safety"), "soft", "shield")));
        var history = Stack(12, _ui.Title(L("This session", "Ta sesja"), 17));
        if (_host.Receipts.Count == 0) history.Children.Add(_ui.Note(L("Finished interactions will appear here.", "Tutaj pojawią się zakończone interakcje.")));
        foreach (var item in _host.Receipts)
        {
            var label = _host.Catalog.Interactions[item.Kind].Title.In(_prefs.Locale);
            var status = item.Status switch
            {
                ReceiptStatus.Completed => L("Completed", "Ukończono"),
                ReceiptStatus.Dismissed => L("Dismissed", "Zamknięto"),
                ReceiptStatus.Stopped => L("Stopped", "Zatrzymano"),
                _ => L("Unconfirmed", "Niepotwierdzone"),
            };
            var source = item.Local ? L("Playground", "Plac zabaw") : L("Incoming", "Przychodzące");
            history.Children.Add(Columns("*,Auto,Auto", 12, Stack(3, _ui.Text(label), _ui.Note(source)),
                _ui.Note(status), _ui.Note(item.Time.ToString("HH:mm"))));
        }
        return Stack(16, hero, ResponsiveColumns("*,*", 16, 548, permissions, sessions), _ui.Card(history));
    }
}
