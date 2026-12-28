using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.Layout;
using YoursRemotely.Desktop.Platform;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed partial class ShellWindow
{
    private Control Permissions()
    {
        if (_host.Client?.SavingPermissions == true)
            return _ui.Card(Stack(12, _ui.Title(L("Saving permissions…", "Zapisywanie uprawnień…"), 20),
                _ui.Note(L("Removed interactions are blocked on this computer. New ones require confirmation from the service. You can still pause or stop now.",
                    "Usunięte interakcje są już zablokowane na tym komputerze. Nowe wymagają potwierdzenia serwera. Nadal możesz wstrzymać lub zatrzymać interakcje."))));
        if (!_host.Attached)
            return _ui.Card(Stack(14, _ui.Title(L("Connect a device first", "Najpierw połącz urządzenie")),
                _ui.Note(L("Remote interactions are disabled. The offline Playground is always available.",
                    "Interakcje zdalne są wyłączone. Plac zabaw działa bez internetu.")),
                _ui.Button(L("Connect desktop", "Połącz komputer"), () => Navigate("home"), "primary")));

        var checks = new Dictionary<string, CheckBox>();
        var section = Stack(12, _ui.Title(L("Allowed on this computer", "Dozwolone na tym komputerze"), 20),
            _ui.Note(L("This list limits what the computer can receive. Choose who can send these interactions separately. Changes stop current work. Removed types are also withdrawn from grants and links.",
                "Ta lista ogranicza możliwości komputera. Osobno wybierzesz, kto może wysyłać te interakcje. Zmiany zatrzymują aktywne interakcje. Odznaczone typy znikną też z uprawnień i linków.")));
        foreach (var (kind, module) in _host.Catalog.Interactions)
        {
            var checkbox = _ui.Check(module.Title.In(_prefs.Locale), _host.EffectivePermissions.Contains(kind));
            ToolTip.SetTip(checkbox, module.Description.In(_prefs.Locale));
            checks[kind] = checkbox;
        }
        section.Children.Add(ResponsiveGrid("*,*", 18, 4, 412, checks.Values.ToArray()));
        section.Children.Add(_ui.Note(L("Surprise needs at least two of Message, Overlay, Reaction and Sound. Points also require opt-in in the web app.",
            "Niespodzianka wymaga dwóch opcji spośród wiadomości, nakładki, reakcji i dźwięku. Punkty wymagają też zgody w aplikacji internetowej.")));
        var save = _ui.Button(L("Save permissions", "Zapisz uprawnienia"), () => _host.Run(async () =>
        {
            var selected = checks.Where(c => c.Value.IsChecked == true).Select(c => c.Key).ToArray();
            if (selected.Contains("random") && selected.Intersect(["message", "overlay", "reaction", "sound"]).Count() < 2)
            {
                _host.Alert(L("Choose at least two options for Surprise.", "Wybierz przynajmniej dwie opcje dla niespodzianki."));
                return;
            }
            await _host.ApplyPermissions(selected);
        }), "primary", "check");
        var none = _ui.Button(L("Clear selection", "Odznacz wszystko"), () =>
        {
            foreach (var box in checks.Values) box.IsChecked = false;
        });
        section.Children.Add(ResponsiveColumns("Auto,Auto", 10, 360, save, none));
        save.HotKey = new KeyGesture(Key.S, KeyModifiers.Control);
        ToolTip.SetTip(save, "Ctrl+S");
        section.Loaded += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (_page == "permissions" && section.IsLoaded) checks.Values.First().Focus();
        }, DispatcherPriority.Loaded);
        return Stack(14, _ui.Card(section), _ui.Card(Stack(10,
            _ui.Title(L("People and links", "Osoby i linki"), 18),
            _ui.Note(L("Choose who can start interactions within the limits above. A preset only fills in the form.",
                "Wybierz, kto może uruchamiać interakcje w powyższych granicach. Zestaw tylko wypełnia formularz.")),
            Actions(_ui.Button(L("Friends and groups", "Znajomi i grupy"), () => Navigate("people"), "accent"),
                _ui.Button(L("Open Links", "Otwarte linki"), () => Navigate("links"), "accent"),
                _ui.Button(L("Presets", "Zestawy"), PresetEditor, "soft")))));
    }

    private Control Safety()
    {
        var heading = _host.Paused ? L("Interactions are paused", "Interakcje wstrzymane") :
            L("You’re in control", "Ty decydujesz");
        var urgent = _ui.Card(Stack(12, _ui.Title(heading),
            _ui.Text(L("Stop closes all requests on this computer immediately, even offline. It also asks the service to end active sessions and suspend links.",
                "Zatrzymanie natychmiast zamyka wszystkie prośby na komputerze, także offline. Serwer zakończy aktywne sesje i zawiesi linki.")),
            _ui.Button(L("Emergency stop", "Zatrzymaj wszystko"), _host.EmergencyStop, "danger", "stop")), 24, _ui.DangerSoft);
        var controls = _host.Controls;
        var links = _ui.Button(controls.LinksOff ? L("Enable links", "Włącz linki") : L("Disable links", "Wyłącz linki"),
            () => _host.ToggleLinks(controls));
        links.IsEnabled = controls.LinksEnabled;
        var list = Stack(19,
            Columns("*,Auto", 10, _ui.Title(L("Open Links", "Otwarte linki"), 16), links),
            _ui.Note(L("Pausing and suspending links ends existing guest sessions. Resuming never replays requests.",
                "Wstrzymanie interakcji lub linków kończy sesje gości. Wznowienie nie odtwarza próśb.")),
            Columns("*,Auto", 10, _ui.Title(L("Activity", "Aktywność"), 16),
                _ui.Badge(L($"{_host.Active} active", $"Aktywne: {_host.Active}"))));
        foreach (var window in _host.ActiveWindows)
        {
            list.Children.Add(Columns("*,Auto,Auto", 10,
                Stack(4, _ui.Text(window.Summary, 14), _ui.Note(window.Phase)),
                _ui.Button(L("Show", "Pokaż"), window.ShowHere, "accent"),
                _ui.Button(L("Dismiss", "Zamknij"), window.Cancel)));
        }
        list.Children.Add(_ui.Button(L("Manage sessions and blocks", "Zarządzaj sesjami i blokadami"), () => Web("/safety"), "accent", "arrow"));
        return Stack(16, urgent, _ui.Card(list));
    }

    private CheckBox Setting(string name, bool enabled, Action<bool> set)
    {
        var toggle = _ui.Check(name, enabled);
        toggle.IsCheckedChanged += (_, _) =>
        {
            set(toggle.IsChecked == true);
            _host.Save();
        };
        return toggle;
    }

#if WINDOWS
    private Control ShortcutSettings()
    {
        var choices = new ContentControl();
        void Choose(string shortcut)
        {
            if (!_host.StopShortcut.TrySet(shortcut))
            {
                _host.Alert(_host.ShortcutConflict);
                return;
            }
            if (_host.Notice == _host.ShortcutConflict) _host.Alert(null);
            _prefs.StopShortcut = shortcut;
            _host.Save();
            ShowOptions();
        }
        void ShowOptions()
        {
            var current = _host.StopShortcut.Current;
            var keys = new[] { "off", "F8", "F9", "F10" };
            choices.Content = Actions(keys.Select(key =>
                _ui.Button(key == "off" ? L("Off", "Wyłączony") : "Ctrl+Alt+Shift+" + key,
                    () => Choose(key), key == current ? "accent" : "soft", key == current ? "check" : null)).ToArray());
        }
        ShowOptions();
        return _ui.Card(Stack(10, _ui.Title(L("Emergency stop shortcut", "Skrót awaryjnego zatrzymania"), 18),
            _ui.Note(L("Stops interactions even while using another app. Windows handles this shortcut.",
                "Zatrzymuje interakcje także w innych aplikacjach. Skrót obsługuje system Windows.")), choices));
    }
#endif

    private Control Settings()
    {
        var languages = new ComboBox { ItemsSource = new[] { "English", "Polski" }, SelectedIndex = _prefs.Locale == "pl" ? 1 : 0 };
        languages.SelectionChanged += (_, _) =>
        {
            _prefs.Locale = languages.SelectedIndex == 1 ? "pl" : "en";
            _host.RefreshAppearance();
        };
        var accents = new ComboBox
        {
            ItemsSource = new[] { L("Violet", "Fiolet"), L("Ocean", "Ocean"), L("Forest", "Las") },
            SelectedIndex = _prefs.Accent switch { "ocean" => 1, "forest" => 2, _ => 0 },
        };
        accents.SelectionChanged += (_, _) =>
        {
            _prefs.Accent = accents.SelectedIndex switch { 1 => "ocean", 2 => "forest", _ => "violet" };
            _host.RefreshAppearance();
        };
        var theme = new ComboBox
        {
            ItemsSource = new[] { L("Follow system", "Jak w systemie"), L("Light", "Jasny"), L("Dark", "Ciemny") },
            SelectedIndex = _prefs.Appearance switch { "light" => 1, "dark" => 2, _ => 0 },
        };
        theme.SelectionChanged += (_, _) =>
        {
            if (theme.SelectedIndex < 0) return;
            _prefs.Appearance = theme.SelectedIndex switch { 1 => "light", 2 => "dark", _ => "system" };
            _host.RefreshAppearance();
        };
        var appearance = _ui.Card(Stack(10, _ui.Title(L("Appearance", "Wygląd"), 18),
            ResponsiveColumns("*,*,*", 15, 520, _ui.Field(L("Language", "Język"), languages),
                _ui.Field(L("Theme", "Motyw"), theme), _ui.Field(L("Accent", "Kolor"), accents)),
            Setting(L("Reduce motion", "Ogranicz ruch"), _prefs.ReducedMotion, value => _prefs.ReducedMotion = value)));
        var system = Stack(5, _ui.Title(L("System tray", "Zasobnik systemowy"), 18));
        if (_host.TrayAvailable)
        {
            system.Children.Add(Setting(L("Close to the tray instead of exiting", "Przy zamykaniu przenieś do zasobnika"), _prefs.CloseToTray, v => _prefs.CloseToTray = v));
            system.Children.Add(Setting(L("Start minimized when opened manually", "Przy ręcznym uruchomieniu otwieraj w zasobniku"), _prefs.StartMinimized, v => _prefs.StartMinimized = v));
            system.Children.Add(_ui.Note(L("Minimizing always hides the window in the tray. Choose Exit to quit completely.",
                "Minimalizacja chowa okno do zasobnika. Wybierz Zakończ, aby zamknąć aplikację.")));
        }
        else system.Children.Add(_ui.Note(L("No tray detected. Closing will exit the application.", "Nie wykryto zasobnika. Zamknięcie zakończy aplikację.")));
        system.Children.Add(_ui.Button(L("Interaction notifications", "Powiadomienia o interakcjach"), NotificationSettings, "accent"));
        if (Preferences.SupportsStartup)
        {
            try
            {
                var startup = _ui.Check(L("Launch when I sign in to Windows", "Uruchamiaj przy logowaniu do Windows"), Preferences.StartupEnabled());
                var previous = startup.IsChecked;
                startup.IsCheckedChanged += (_, _) =>
                {
                    if (startup.IsChecked == previous) return;
                    try
                    {
                        Preferences.SetStartup(startup.IsChecked == true);
                        previous = startup.IsChecked;
                    }
                    catch (Exception)
                    {
                        startup.IsChecked = previous;
                        startup.IsEnabled = false;
                        _host.Alert(L("Windows startup could not be changed.", "Nie udało się zmienić ustawień startowych Windows."));
                    }
                };
                system.Children.Add(startup);
                system.Children.Add(_ui.Note(L("Windows sign-in starts the app in the system tray. Your pause and emergency stop stay in effect.",
                    "Po zalogowaniu do Windows aplikacja uruchamia się w zasobniku. Pauza i zatrzymanie awaryjne pozostają aktywne.")));
            }
            catch (Exception)
            {
                system.Children.Add(_ui.Note(L("Windows startup is unavailable.", "Uruchamianie z Windows jest niedostępne.")));
            }
        }
        var result = Stack(16, appearance, _ui.Card(system));
#if WINDOWS
        result.Children.Add(ShortcutSettings());
#endif
        if (_host.Device != null)
        {
            if (_host.Attached)
            {
                result.Children.Insert(0, AccountSecurity(_host.Device));
                result.Children.Insert(1, _ui.Button(L("Devices and sessions", "Urządzenia i sesje"), Devices, "accent", "desktop"));
            }
            var confirm = new ContentControl();
            var remove = _ui.Button(L("Sign out", "Wyloguj się"), () =>
                confirm.Content = Stack(10,
                    _ui.Note(L("This removes your desktop credentials, associated links and device history. Continue?",
                        "Usuniemy dane połączenia, powiązane linki i historię urządzenia. Kontynuować?")),
                    Row(8, _ui.Button(L("Remove", "Usuń"), () => _host.Run(() => _host.Disconnect(true)), "danger"),
                        _ui.Button(L("Cancel", "Anuluj"), () => confirm.Content = null))), "stop");
            var device = Stack(10, _ui.Title(_host.Client?.Gate.ServerLabel ?? _host.Device.Label, 17));
            if (Preferences.SupportsStartup && _host.Attached)
            {
                var remember = _ui.Check(L("Remember on this PC", "Zapamiętaj na tym komputerze"), _prefs.EncryptedDevice != null);
                remember.IsCheckedChanged += (_, _) =>
                {
                    bool requested = remember.IsChecked == true;
                    if (requested == (_prefs.EncryptedDevice != null)) return;
                    try
                    {
                        _prefs.Remember(requested ? _host.Device : null);
                        _prefs.RememberSignIn = requested;
                        _host.Save();
                    }
                    catch (System.Security.Cryptography.CryptographicException)
                    {
                        remember.IsChecked = false;
                        _host.Alert(L("Windows could not save the device credential.", "Windows nie zapisał danych połączenia."));
                    }
                };
                device.Children.Add(remember);
            }
            device.Children.Add(_ui.Note(L("Without a saved sign-in, the next launch needs a new enrollment. Remove unused desktops in Devices and sessions.",
                "Bez zapisanego logowania następne uruchomienie wymaga nowej rejestracji. Usuń nieużywane komputery w sekcji Urządzenia i sesje.")));
            device.Children.Add(remove);
            device.Children.Add(confirm);
            result.Children.Add(_ui.Card(device));
        }
        return result;
    }
}
