using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Threading;
using YoursRemotely.Core;
using YoursRemotely.Desktop.Platform;
using YoursRemotely.Desktop.Views;
using Design = YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop;

internal sealed class AppHost
{
    private readonly IClassicDesktopStyleApplicationLifetime _lifetime;
    private readonly IStatusTray _tray;
#if WINDOWS
    internal WindowsStopShortcut StopShortcut { get; }
    internal string ShortcutConflict => L("That emergency shortcut is unavailable. Choose a different one in Settings.",
        "Ten skrót awaryjny jest niedostępny. Wybierz inny w Ustawieniach.");
#endif
    private readonly Dictionary<string, InteractionSession> _remote = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _visibilityCheck = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly List<InteractionSession> _previews = [];
    private bool _updating, _refreshPending;
    private readonly System.Diagnostics.Stopwatch _lastRemoteTab = new();
    public const int PreviewLimit = 6;
    public event Action? EffectsChanged;
    private string _effectKey = "";
    private DeviceApi? _api;
    private bool _ready;
    private bool _revocationShown;
    private bool _localPause;
    private bool _busy;
    private readonly bool _loadError;
    public Preferences Prefs { get; }
    public Design Ui { get; }
    public ShellWindow Main { get; }
    public Catalog Catalog { get; } = Catalog.Load();
    public Enrollment? Device { get; private set; }
    public Receiver? Client { get; private set; }
    public List<Receipt> Receipts { get; } = [];
    public bool Exiting { get; private set; }
    public bool TrayAvailable => _tray.Available;
    public bool Attached => Client is { Status: not ConnectionStatus.Revoked };
    public bool Paused => Attached ? Client!.Gate.Paused : _localPause;
    public bool LinksOff => !Attached || Client!.Gate.LinksOff;
    public SafetyControls Controls => new(Paused, LinksOff, Attached, Client?.CanResume == true,
        Client?.Gate.Generation, Client?.Gate.SafetyRevision ?? 0);
    public string[] EffectivePermissions => Client?.Gate.ServerPermissions is { } available
        ? Prefs.Permissions.Intersect(available).ToArray() : Prefs.Permissions;
    public bool PendingSafety => (Client?.Safety ?? Prefs.Safety).Pending;
    private int _saveRetries;
    public bool SettingsUnsaved { get; private set; }
    public bool Connected => Client?.Status == ConnectionStatus.Online;
    public AvailabilityMenu Availability => new(!Attached ? "offline" :
        Client!.Safety.Availability == "online" ? Client.Gate.ServerAvailability : Client.Safety.Availability, Prefs.Locale);
    public IEnumerable<InteractionSession> ActiveEffects => _remote.Values.Concat(_previews).Where(effect => !effect.Closed);
    public IReadOnlyList<InteractionSession> Previews => _previews;
    public int Active => ActiveEffects.Count();
    public string? Notice { get; private set; }

    private string L(string en, string pl) => Prefs.L(en, pl);
    public string ClockAdvice => L("Time mismatch. Synchronize your system clock in Date & time settings, then check your connection.",
        "Niezgodność czasu. Zsynchronizuj zegar systemowy w ustawieniach daty i godziny, a potem sprawdź połączenie.");

    public string Status => Client?.Status switch
    {
        ConnectionStatus.Connecting => L("Connecting", "Łączenie"),
        ConnectionStatus.Retrying => L("Reconnecting", "Ponowne łączenie"),
        ConnectionStatus.Revoked => L("Sign in again", "Zaloguj się ponownie"),
        ConnectionStatus.RestartRequired => L("Restart required", "Uruchom ponownie"),
        ConnectionStatus.UpdateRequired => L("Update the app to reconnect", "Zaktualizuj aplikację, aby się połączyć"),
        ConnectionStatus.InvalidState => L("Invalid connection", "Nieprawidłowe połączenie"),
        ConnectionStatus.ClockSkew => L("Sync system clock", "Zsynchronizuj zegar"),
        ConnectionStatus.Online when !PendingSafety && (Paused || LinksOff) && !Client.CanResume =>
            L("Updating safety", "Aktualizacja zabezpieczeń"),
        ConnectionStatus.Online => Paused ? L("Paused", "Wstrzymano") :
            Active > 0 ? L("Interaction active", "Aktywna interakcja") : L("Connected", "Połączono"),
        _ => L("Offline", "Offline")
    };

    public AppHost(IClassicDesktopStyleApplicationLifetime lifetime)
    {
        _lifetime = lifetime;
        Prefs = Preferences.Load(out _loadError);
        _localPause = Prefs.Safety.Paused;
        Ui = new Design(Prefs);
        Application.Current!.ActualThemeVariantChanged += SystemAppearanceChanged;
        Theme();
        _tray = StatusTray.Create(Dispatch);
#if WINDOWS
        StopShortcut = new WindowsStopShortcut(() => { if (!Exiting) EmergencyStop(); });
#endif
        Main = new ShellWindow(this);
    }

    public void Start()
    {
#if WINDOWS
        if (!StopShortcut.TrySet(Prefs.StopShortcut)) Alert(ShortcutConflict);
#endif
        if (_loadError) Alert(L("Settings are unreadable or incomplete. Paused here. Check your account in Safety Center.",
            "Ustawienia są nieczytelne lub niepełne. Wstrzymano lokalnie. Sprawdź konto w sekcji Bezpieczeństwo."));
        try
        {
            if (Prefs.Restore() is { } device)
                Attach(new DeviceApi(ServiceOrigin.Authority), device);
        }
        catch (Exception)
        {
            Prefs.Remember(null);
            Alert(L("Saved sign-in is unavailable. Check your system date and time, then sign in again.",
                "Nie można przywrócić logowania. Sprawdź datę i godzinę systemową, a potem zaloguj się ponownie."));
        }
        _ready = true;
        Main.Render();
        Update();
        bool hide = Program.Startup || (Prefs.StartMinimized && Prefs.Onboarded);
        if (!TrayAvailable || !hide || Notice != null || PendingSafety || SettingsUnsaved) Show();
        Program.SetLauncher(launch =>
        {
            if (Exiting) return;
            Show();
            if (launch.Invitation) Run(() => Main.OpenInvitation(launch));
        });
        _visibilityCheck.Tick += (_, _) =>
        {
            if (Exiting) return;
            if (!Main.IsVisible && !TrayAvailable)
            {
                Show();
                if (Notice == null)
                    Alert(L("The tray icon could not be found. You can pause, stop or exit here.",
                        "Nie znaleziono ikony w zasobniku. Tutaj możesz wstrzymać interakcje, zatrzymać je lub wyjść."));
                _tray.RestoreRegistration();
            }
            // Retry the latest local state after a transient sharing failure. Never replay a stale snapshot.
            if (SettingsUnsaved && _saveRetries > 0)
            {
                _saveRetries--;
                TrySave();
            }
        };
        _visibilityCheck.Start();
        _lifetime.ShutdownRequested += (_, _) =>
        {
            if (!Exiting) CloseLocal();
        };
    }

    private void SystemAppearanceChanged(object? sender, EventArgs e) =>
        Ui.ApplyTheme(Application.Current!.ActualThemeVariant == ThemeVariant.Dark);

    private void Theme()
    {
        var app = Application.Current!;
        app.RequestedThemeVariant = Prefs.Appearance switch
        {
            "dark" => ThemeVariant.Dark, "light" => ThemeVariant.Light, _ => ThemeVariant.Default,
        };
        Ui.ApplyTheme(app.ActualThemeVariant == ThemeVariant.Dark);
    }

    public void Save()
    {
        Prefs.Onboarded = true;
        _saveRetries = 3;
        TrySave();
    }

    private void TrySave()
    {
        var failed = !Prefs.Save();
        if (failed == SettingsUnsaved) return;
        SettingsUnsaved = failed;
        if (_ready) Main.ShowNotice();
        if (failed && !Main.IsVisible && _ready && !Exiting) Show();
    }

    public void Show(string? page = null)
    {
        if (Exiting) return;
        if (page != null) Main.Navigate(page);
        var maximized = Main.WindowState == WindowState.Maximized || Prefs.MainWindow?.Maximized == true;
        if (Main.WindowState == WindowState.Minimized) Main.WindowState = WindowState.Normal;
        Main.Show();
        if (maximized) Main.WindowState = WindowState.Maximized;
        else Design.RestoreBounds(Main);
        Main.Activate();
        Main.Focus();
    }

    public void Alert(string? message)
    {
        Notice = message;
        if (_ready) Main.ShowNotice();
    }

    public void Run(Func<Task> operation)
    {
        _ = ReportAsync(operation);
    }

    private async Task ReportAsync(Func<Task> operation)
    {
        try { await operation(); }
        catch (Exception e) when (e is ServiceException or HttpRequestException or TaskCanceledException or InvalidOperationException or ArgumentException or IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            if (Exiting) return;
            Alert(Describe(e));
            if (!Main.IsVisible) Show();
        }
    }

    public string Describe(Exception error) => error switch
    {
        ClockSkewException => ClockAdvice,
        InvalidDataException or System.Text.Json.JsonException => L("Unexpected server response. Verify the connection and settings before continuing.",
            "Nieoczekiwana odpowiedź serwera. Sprawdź połączenie i ustawienia przed kontynuowaniem."),
        ServiceException { Code: "device_busy" } => L("A device change is in progress. Try again in a moment.",
            "Trwa zmiana ustawień urządzenia. Spróbuj ponownie za chwilę."),
        ServiceException { Code: "device_limit" } => L("You have 20 desktops. Remove an unused device in web Settings before connecting.",
            "Masz już 20 komputerów. Przed połączeniem usuń nieużywany komputer w ustawieniach w przeglądarce."),
        ServiceException { Code: "device_changed" } => L("Desktop permissions changed. Review the current selection before saving.",
            "Zmieniono uprawnienia komputera. Sprawdź bieżący wybór przed zapisem."),
        ServiceException { Code: "device_name_taken" } => L("Another computer already uses that name. Choose a different one.",
            "Inny komputer ma już taką nazwę. Wybierz inną."),
        ServiceException { Code: "safety_changed" or "safety_pending" } => L("Wait for the latest safety status, then review your choice.",
            "Poczekaj na aktualny stan zabezpieczeń i sprawdź swój wybór."),
        ServiceException { Code: "invalid_credentials" } => L("Check your handle and password.", "Sprawdź nazwę i hasło."),
        ServiceException { Code: "handoff_expired" } => L("This one-time code has expired or was used. Open the invitation again in your browser.",
            "Ten jednorazowy kod wygasł lub został użyty. Otwórz ponownie zaproszenie w przeglądarce."),
        ServiceException { Code: "link_invalid" or "invalid_link" } => L("This link is invalid.", "Ten link jest nieprawidłowy."),
        ServiceException { Code: "link_expired" } => L("This link or visit has expired.", "Ten link lub sesja gościa wygasły."),
        ServiceException { Code: "link_used" } => L("This link has reached its limit.", "Limit użyć tego linku został wyczerpany."),
        ServiceException { Code: "link_revoked" } => L("This link or visit has been revoked.", "Ten link lub sesja gościa zostały unieważnione."),
        ServiceException { Code: "link_suspended" } => L("This link is paused.", "Ten link jest wstrzymany."),
        ServiceException { Code: "own_invitation" } => L("This is your own invitation.", "To Twoje własne zaproszenie."),
        ServiceException { Code: "invalid_code" } => L("Check the code or request a new one.", "Sprawdź kod lub poproś o nowy."),
        ServiceException { Status: 429 } => L("Too many attempts. Try again later.", "Zbyt wiele prób. Spróbuj później."),
        ServiceException { Code: "empty_members" } => L("Choose at least one group member.", "Wybierz co najmniej jednego członka grupy."),
        ServiceException { Code: "empty_scope" } => L("Choose at least one interaction.", "Wybierz co najmniej jedną interakcję."),
        ServiceException { Code: "device_unavailable" } => L("This computer is unavailable.", "Ten komputer jest niedostępny."),
        ServiceException { Code: "preset_changed" } => L("The preset changed. Reopen it before editing.", "Zestaw uległ zmianie. Otwórz go ponownie przed edycją."),
        ServiceException { Code: "permission_denied" } => L("Access has changed. Check current permissions.", "Dostęp się zmienił. Sprawdź bieżące uprawnienia."),
        ServiceException { Status: 422 } => L("Check the fields and permissions.", "Sprawdź pola i uprawnienia."),
        ServiceException { Status: 401 } => L("This device is no longer authorized.", "To urządzenie nie ma już dostępu."),
        ServiceException { Code: "conflict" } => L("That handle is already in use.", "Ta nazwa użytkownika jest już zajęta."),
        _ => L("Couldn’t complete that action. Check the connection and try again.", "Nie udało się ukończyć operacji. Sprawdź połączenie i spróbuj ponownie.")
    };

    public async Task Enroll(bool register, string handle, string password, string? email)
    {
        if (_busy) throw new ServiceException("device_busy", 409);
        if (Device != null) return;
        _busy = true;
        DeviceApi? api = null;
        try
        {
            api = new DeviceApi(ServiceOrigin.Authority);
            var label = L("My computer", "Mój komputer");
            var remember = Preferences.SupportsStartup && Prefs.RememberSignIn;
            var device = register
                ? await api.RegisterAsync(handle, password, label, Prefs.Locale, email)
                : await api.EnrollAsync(handle, password, label);
            if (Exiting) return;
            Alert(null);
            Prefs.Safety = Prefs.Safety.ForNewEnrollment();
            Prefs.Permissions = [];
            try { Prefs.Remember(remember ? device : null); }
            catch (System.Security.Cryptography.CryptographicException) { Prefs.Remember(null); }
            Save();
            Attach(api, device);
            api = null;
            Main.Navigate(register && !string.IsNullOrEmpty(email) ? "settings" : "home");
            Main.ContinueInvitation();
            if (remember && Prefs.EncryptedDevice == null)
                Alert(L("Connected for this session only. Windows credential storage is unavailable.",
                    "Połączono tylko na tę sesję. Magazyn poświadczeń Windows jest niedostępny."));
        }
        finally
        {
            api?.Dispose();
            _busy = false;
        }
    }

    private void Attach(DeviceApi api, Enrollment device)
    {
        // Never carry private activity from Playground or a previous enrollment into another account.
        StopPreviews();
        Receipts.Clear();
        _api = api;
        _revocationShown = false;
        Device = device;
        Client = new Receiver(api, device, Catalog, Prefs.Safety);
        Client.Changed += Update;
        Client.PermissionsChanged += allowed =>
        {
            Prefs.Permissions = allowed;
            Save();
        };
        Client.SafetyChanged += safety =>
        {
            Prefs.Safety = safety;
            _localPause = safety.Paused;
            Save();
        };
        Client.Problem += code => Alert(code == "sync_pending" ?
            L("Stopped here. Server confirmation is pending.", "Zatrzymano lokalnie. Oczekiwanie na potwierdzenie serwera.") :
            L("The result couldn’t be confirmed.", "Nie udało się potwierdzić wyniku."));
        Client.Start();
    }

    public DeviceApi ApiFor(Enrollment displayed) =>
        _api != null && Device == displayed && Attached && !Exiting && !_busy ? _api :
            throw new ServiceException("device_changed", 409);

    public async Task ApplyPermissions(string[] selected)
    {
        if (_busy) throw new ServiceException("device_busy", 409);
        if (Client is not { } client || !Attached) return;
        try
        {
            await client.UpdatePermissionsAsync(selected);
            if (!Exiting && Client == client)
                Alert(L("Permissions saved.", "Zapisano uprawnienia."));
        }
        catch (Exception e)
        {
            if (Exiting || Client != client || _busy) return;
            Alert(e is ServiceException { Code: "device_changed" or "device_busy" } ? Describe(e) :
                L("Removed permissions are blocked here. Review and save again when connected.",
                    "Usunięte uprawnienia są tu zablokowane. Po połączeniu sprawdź je i zapisz ponownie."));
        }
    }

    public async Task Disconnect(bool revoke)
    {
        if (Client == null || Device == null || _api == null || _busy) return;
        _busy = true;
        var api = _api;
        var device = Device;
        try
        {
            await Client.DisposeAsync();
            StopPreviews();
            Receipts.Clear();
            Client = null;
            Device = null;
            _api = null;
            Prefs.Remember(null);
            Prefs.Permissions = [];
            Prefs.Safety = Prefs.Safety.ForNewEnrollment();
            Save();
            Main.Navigate("home");
            Update();
            if (revoke)
            {
                try { await api.RevokeAsync(device); }
                catch (ServiceException e) when (e.Status is 401 or 404) { }
                catch (Exception)
                {
                    Alert(L("Disconnected locally. Remove this device in web Settings to finish revocation.",
                        "Rozłączono lokalnie. Usuń urządzenie w ustawieniach przeglądarki, aby cofnąć dostęp."));
                }
            }
        }
        finally { api.Dispose(); _busy = false; }
    }

    public bool Preview(InteractionSpec spec)
    {
        if (Paused || Exiting || _previews.Count >= PreviewLimit || !Catalog.Validate(spec)) return false;
        if (Exclusive(spec.Kind) && ActiveEffects.Any(e => e.Kind == spec.Kind)) return false;
        var session = new InteractionSession(this, spec, null);
        _previews.Add(session);
        session.Start();
        Update();
        return true;
    }

    private static bool Exclusive(string kind) => kind is "keyboard_mess" or "image_overlay" or "sound";

    public void StopAllEffects()
    {
        foreach (var session in ActiveEffects.ToArray()) session.Cancel();
    }

    private void StopPreviews()
    {
        foreach (var session in _previews.ToArray()) session.End();
    }

    // Also cap handoffs on the receiving device, independently of server limits and reconnects.
    public bool ReserveRemoteTab()
    {
        if (_lastRemoteTab.IsRunning && _lastRemoteTab.Elapsed < TimeSpan.FromMinutes(1)) return false;
        _lastRemoteTab.Restart();
        return true;
    }

    public void Receipt(InteractionSession session, string kind, ReceiptStatus result)
    {
        bool local = _previews.Remove(session);
        Receipts.Insert(0, new Receipt(kind, result, local, DateTimeOffset.Now));
        if (Receipts.Count > 10) Receipts.RemoveAt(10);
        if (!Exiting) Update();
    }

    private void Update()
    {
        if (Exiting) return;
        // A session can finish during Start (e.g. unavailable sound) or synchronously dismiss
        // a request. Reconcile from a fresh snapshot instead of iterating a stale one recursively.
        if (_updating) { _refreshPending = true; return; }
        _updating = true;
        try
        {
            do
            {
                _refreshPending = false;
                Reconcile();
            } while (_refreshPending && !Exiting);
        }
        finally { _updating = false; }
    }

    private void Reconcile()
    {
        if (Paused) StopPreviews();
        var active = Client?.Running.ToArray() ?? [];
        foreach (var (id, window) in _remote.ToArray())
        {
            var current = active.FirstOrDefault(x => x.Request.Id == id);
            if (current == null)
            {
                _remote.Remove(id);
                window.End();
            }
            else window.Refresh(current);
        }
        if (Client?.Status == ConnectionStatus.Revoked)
        {
            Receipts.Clear();
            if (!_revocationShown && _ready)
            {
                _revocationShown = true;
                Main.Navigate("home");
            }
            if (Prefs.EncryptedDevice != null)
            {
                Prefs.Remember(null);
                Save();
            }
        }
        foreach (var invite in active)
        {
            if (_remote.ContainsKey(invite.Request.Id)) continue;
            var kind = invite.Request.Kind;
            if (Exclusive(kind) && ActiveEffects.Any(e => e.Kind == kind))
            {
                Client?.Dismiss(invite.Request);
                continue;
            }
            var session = new InteractionSession(this, invite.Request.Spec, invite);
            _remote[invite.Request.Id] = session;
            session.Start();
            if (!session.Closed && kind is not ("sound" or "keyboard_mess") && Prefs.NotifyFor(kind) && !Main.IsVisible)
                _tray.Notify(Brand.Name, L("An authorized interaction started.", "Rozpoczęto dozwoloną interakcję."));
        }
        var color = Paused || Availability.Current == "dnd" ? "paused" : Active > 0 ? "active" :
            Connected && Availability.Current != "offline" ? "ready" : "offline";
        var trayStatus = PendingSafety ? Status + L(" · Local only", " · Tylko lokalnie") : Status;
        _tray.Update(new TrayState(color, trayStatus, L("Open application", "Otwórz aplikację"),
            Paused ? L("Resume interactions", "Wznów interakcje") : L("Pause interactions", "Wstrzymaj interakcje"),
            LinksOff ? L("Enable Open Links", "Włącz otwarte linki") : L("Disable Open Links", "Wyłącz otwarte linki"),
            L("Emergency stop", "Zatrzymaj wszystko"), L("Settings", "Ustawienia"), L("Exit application", "Zakończ aplikację"), Controls, Availability));
        if (_ready) Main.Refresh();
        var key = string.Join(',', ActiveEffects.Select(e => e.ActivityKey));
        if (key != _effectKey)
        {
            _effectKey = key;
            EffectsChanged?.Invoke();
        }
    }

    public void EmergencyStop()
    {
        _localPause = true;
        if (Attached) Client!.EmergencyStop();
        else
        {
            Prefs.Safety = new LocalSafety(true, true);
            Update();
            Save();
        }
        Main.StopGuest();
        Alert(L("Stopped on this computer.", "Zatrzymano na tym komputerze."));
        if (!Main.IsVisible && Prefs.Notifications) _tray.Notify(Brand.Name,
            L("Stopped here. Check Safety Center for account status.", "Zatrzymano lokalnie. Sprawdź stan konta w sekcji Bezpieczeństwo."));
    }

    private bool ConfirmCurrent(SafetyControls displayed)
    {
        if (displayed == Controls) return true;
        Alert(Describe(new ServiceException("safety_changed", 409)));
        if (!Main.IsVisible) Show();
        return false;
    }

    public void TogglePause(SafetyControls displayed)
    {
        if (displayed.Paused && !ConfirmCurrent(displayed)) return;
        Alert(null);
        if (Client == null || Client.Status == ConnectionStatus.Revoked)
        {
            _localPause = !displayed.Paused;
            Prefs.Safety = Prefs.Safety with { Paused = _localPause };
            Save();
            Update();
        }
        else if (displayed.Paused) Run(() => Client.ResumeAsync(false, displayed.Revision));
        else Client.Pause();
    }

    public void ToggleLinks(SafetyControls displayed)
    {
        if (!Attached || Client == null) return;
        if (displayed.LinksOff && !ConfirmCurrent(displayed)) return;
        Alert(null);
        if (displayed.LinksOff) Run(() => Client.ResumeAsync(true, displayed.Revision));
        else Client.SuspendLinks();
    }

    public void RefreshAppearance()
    {
        Save();
        Theme();
        Main.Render();
        Update();
    }

    public void BringForward()
    {
        if (Active == 1) ActiveEffects.Single().ShowHere();
        else Show("safety");
    }

    public void SetAvailability(string value, SafetyControls displayed)
    {
        if (!Attached || (AvailabilityState.Allows(value) && !ConfirmCurrent(displayed))) return;
        Run(() => Client!.SetAvailabilityAsync(value, displayed.Revision));
    }

    private void Dispatch(TrayAction action, SafetyControls? displayed)
    {
        if (displayed.HasValue && AvailabilityMenu.Choices.TryGetValue(action, out var value))
        {
            SetAvailability(value, displayed.Value);
            return;
        }
        switch (action)
        {
            case TrayAction.Open: Show(); break;
            case TrayAction.Pause when displayed.HasValue: TogglePause(displayed.Value); break;
            case TrayAction.Links when displayed.HasValue: ToggleLinks(displayed.Value); break;
            case TrayAction.Stop: EmergencyStop(); break;
            case TrayAction.Settings: Show("settings"); break;
            case TrayAction.Exit: _ = Exit(); break;
        }
    }

    public void Quit() => _ = Exit();

    private void CloseLocal()
    {
        Exiting = true;
        Main.RememberBounds();
        _visibilityCheck.Stop();
        Application.Current!.ActualThemeVariantChanged -= SystemAppearanceChanged;
        Program.SetLauncher(null);
        StopPreviews();
        foreach (var window in _remote.Values.ToArray()) window.End();
        _remote.Clear();
#if WINDOWS
        StopShortcut.Dispose();
#endif
        _tray.Dispose();
        if (!Prefs.Save()) Console.Error.WriteLine("Local settings could not be saved before exit.");
    }

    private async Task Exit()
    {
        if (Exiting) return;
        CloseLocal();
        try
        {
            if (Client != null) await Client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException) { Console.Error.WriteLine("Closing after network shutdown timeout."); }
        finally
        {
            _api?.Dispose();
            _lifetime.Shutdown();
        }
    }
}
