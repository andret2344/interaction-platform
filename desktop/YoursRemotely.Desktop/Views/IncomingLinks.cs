using Avalonia.Controls;
using Avalonia.Threading;
using YoursRemotely.Core;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed partial class ShellWindow
{
    private SocialInvitation? _waiting;
    private Action? _stopVisit;
    private int _launchVersion;

    internal async Task OpenInvitation(DesktopLaunch launch)
    {
        var version = ++_launchVersion;
        var view = _body;
        using var api = new DeviceApi(ServiceOrigin.Authority);
        var handoff = await api.RedeemAsync(launch);
        if (_host.Exiting || _launchVersion != version || view != _body) return;
        _waiting = handoff as SocialInvitation;
        if (handoff is GuestAccess visit)
        {
            // Keep the guest role entirely separate from any connected account.
            Panel(L("Guest panel", "Panel gościa"), GuestVisit(visit));
            return;
        }
        ContinueInvitation();
    }

    internal void ContinueInvitation()
    {
        if (_waiting is not { } preview) return;
        if (!_host.Attached)
        {
            if (_host.Device != null)
            {
                _host.Alert(L("Sign out of the disconnected device before signing in again.",
                    "Wyloguj odłączone urządzenie przed ponownym zalogowaniem."));
                return;
            }
            if (_page != "home" || _inPanel) Navigate("home");
            else ShowNotice();
            return;
        }

        _waiting = null;
        if (preview.Expired)
        {
            _host.Alert(_host.Describe(new ServiceException("handoff_expired", 410)));
            return;
        }
        bool group = preview.Kind == "group";
        Panel(group ? L("Group invitation", "Zaproszenie do grupy") : L("Friend invitation", "Zaproszenie do znajomych"),
            async (device, api, ct) =>
            {
                var account = await api.ProfileAsync(device, ct);
                var dismiss = _ui.Button(L("Dismiss", "Zamknij"), () => Navigate("home"));
                if (account.Handle.Equals(preview.Handle, StringComparison.OrdinalIgnoreCase))
                    return _ui.Card(Stack(12, _ui.Title(preview.Label, 20),
                        _ui.Text(L("This is your invitation. Share the original link with someone else.",
                            "To Twoje zaproszenie. Udostępnij oryginalny link innej osobie.")), dismiss));
                if (preview.Expired)
                    return _ui.Card(Stack(12, _ui.Note(_host.Describe(new ServiceException("handoff_expired", 410))), dismiss));
                var confirm = ActionButton(group ? L("Join group", "Dołącz do grupy") :
                    L("Accept invitation", "Przyjmij zaproszenie"), async () =>
                {
                    var current = _body.Content;
                    bool joined;
                    try { joined = await _host.ApiFor(device).AcceptInvitationAsync(device, preview); }
                    catch
                    {
                        if (_body.Content == current) Navigate("home");
                        throw;
                    }
                    if (_host.Exiting || _body.Content != current || device != _host.Device) return;
                    Navigate("people");
                    _host.Alert(!joined ? L("You’re already connected.", "Jesteście już połączeni.") :
                        group ? L("You joined the group.", "Dołączono do grupy.") :
                        L("You’re now friends.", "Jesteście teraz znajomymi."));
                });
                return _ui.Card(Stack(12, _ui.Title(preview.Label, 20),
                    _ui.Text($"{preview.DisplayName} (@{preview.Handle})"),
                    _ui.Note(group ? L($"Join {preview.Group} as @{account.Handle}. Members will see your name and handle.",
                        $"Dołącz do grupy {preview.Group} jako @{account.Handle}. Członkowie zobaczą Twoje imię i nazwę użytkownika.") :
                        L($"Become friends as @{account.Handle}. Your friend can see your availability.",
                            $"Dodaj do znajomych jako @{account.Handle}. Znajomy zobaczy Twoją dostępność.")),
                    _ui.Note(L("No interaction permissions are granted.", "To nie przyznaje uprawnień do interakcji.")),
                    _ui.Note(L("Confirm by ", "Potwierdź do ") + When(preview.ValidUntil)),
                    Actions(confirm, dismiss)));
            });
    }

    internal void StopGuest()
    {
        _launchVersion++;
        _stopVisit?.Invoke();
    }

    private Control GuestVisit(GuestAccess access)
    {
        var status = new ContentControl();
        var composer = new ContentControl { IsEnabled = false };
        var recent = new ContentControl();
        var root = Stack(14, status, composer, recent);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        var lifetime = new CancellationTokenSource();
        var ct = lifetime.Token;
        var api = new DeviceApi(ServiceOrigin.Authority);
        GuestPanel? latest = null;
        string? identity = null;
        bool sending = false, reading = false, ended = false;
        int revision = 0;
        bool Closed() => ct.IsCancellationRequested || _host.Exiting || ended;
        void End(string text)
        {
            if (Closed()) return;
            ended = true;
            timer.Stop();
            _stopVisit = null;
            status.Content = _ui.Card(_ui.Text(text));
            composer.Content = recent.Content = null;
        }

        void Stop()
        {
            if (Closed()) return;
            End(L("Visit stopped here.", "Sesja zatrzymana na tym komputerze."));
            lifetime.Cancel();
            // The browser shares this visit. A service outage cannot delay local Stop.
            if (identity is { } id) _host.Run(async () =>
            {
                using var stopApi = new DeviceApi(ServiceOrigin.Authority);
                await stopApi.LeaveGuestAsync(access, id);
            });
        }

        bool CanSend() => !Closed() && !sending && !_host.Paused && !access.Expired && latest is { CanSend: true };

        async Task Send(InteractionSpec spec)
        {
            if (!CanSend() || latest == null || !latest.Permissions.Contains(spec.Kind)) return;
            sending = true;
            composer.IsEnabled = false;
            try
            {
                await api.SubmitGuestAsync(access, spec, ct);
                if (!Closed()) _host.Alert(L("Interaction sent.", "Wysłano interakcję."));
            }
            catch (Exception) when (ct.IsCancellationRequested) { }
            finally
            {
                sending = false;
                if (!Closed()) await RefreshVisit();
            }
        }

        async Task RefreshVisit()
        {
            if (Closed()) return;
            if (access.Expired) { End(_host.Describe(new ServiceException("link_expired", 410))); return; }
            var tick = ++revision;
            reading = true;
            try
            {
                var panel = await api.GuestAsync(access, ct);
                if (Closed() || tick != revision) return;
                identity ??= panel.SessionId;
                if (identity != panel.SessionId) throw new InvalidDataException("Visit changed");
                var changed = latest == null || !latest.Permissions.SequenceEqual(panel.Permissions);
                latest = panel;
                var leave = ActionButton(L("End visit", "Zakończ sesję"), async () =>
                {
                    await api.LeaveGuestAsync(access, panel.SessionId, ct);
                    End(L("Visit ended.", "Sesja zakończona."));
                }, "stop");
                var condition = _host.Paused ? L("Paused here", "Wstrzymano lokalnie") :
                    panel.Used ? L("Link used", "Link wykorzystany") :
                    !panel.Online ? L("Desktop unavailable", "Komputer niedostępny") :
                    !panel.CanSend ? L("Wait for a free slot", "Poczekaj na zakończenie interakcji") :
                    L("Desktop online", "Komputer online");
                status.Content = _ui.Card(Stack(8, Columns("*,Auto", 10, _ui.Title(condition, 17), leave),
                    _ui.Note(L("Same visit as your browser. Ending it closes both. Expires ", "To ta sama sesja co w przeglądarce. Zakończenie zamknie obie. Wygasa ") + When(panel.ExpiresAt))));
                if (changed) composer.Content = new Playground(_host, new SendTarget(
                    L("Open Link", "Otwarty link"), panel.Permissions, spec => _host.Run(() => Send(spec)))).Build();
                composer.IsEnabled = CanSend();
                composer.IsVisible = !panel.Used;
                var history = Stack(10, _ui.Title(L("Your interactions", "Twoje interakcje"), 16));
                foreach (var request in panel.Requests.Take(5))
                {
                    var label = _ui.Text(KindLabel(request.Kind) + " · " + ActivityStatus(request.Status));
                    if (!request.Active) { history.Children.Add(label); continue; }
                    history.Children.Add(Columns("*,Auto", 10, label,
                        ActionButton(L("Cancel", "Anuluj"), async () =>
                        {
                            await api.CancelGuestAsync(access, request.Id, ct);
                            await RefreshVisit();
                        }, "stop")));
                }
                recent.Content = panel.Requests.Length > 0 ? _ui.Card(history) : null;
            }
            catch (Exception error) when (error is HttpRequestException or ServiceException or OperationCanceledException
                or InvalidDataException or IOException or System.Text.Json.JsonException or ObjectDisposedException)
            {
                if (Closed() || tick != revision) return;
                composer.IsEnabled = false;
                if (error is ServiceException { Status: 401 or 403 or 410 } || error is InvalidDataException or System.Text.Json.JsonException)
                {
                    End(error is ServiceException { Status: 401 } ? L("Visit ended.", "Sesja zakończona.") : _host.Describe(error));
                    return;
                }
                timer.Interval = TimeSpan.FromSeconds(10);
                status.Content = _ui.Note(L("Reconnecting to your guest visit…", "Ponowne łączenie z sesją gościa…"));
                return;
            }
            finally { if (tick == revision) reading = false; }
            timer.Interval = TimeSpan.FromSeconds(3);
        }

        timer.Tick += (_, _) => { if (!reading && !sending && IsVisible) _host.Run(RefreshVisit); };
        root.Loaded += (_, _) =>
        {
            _stopVisit = Stop;
            timer.Start();
            _host.Run(RefreshVisit);
        };
        root.Unloaded += (_, _) =>
        {
            if (_stopVisit == Stop) _stopVisit = null;
            timer.Stop();
            lifetime.Cancel();
            lifetime.Dispose();
            api.Dispose();
        };
        status.Content = _ui.Note(L("Checking access…", "Sprawdzanie dostępu…"));
        return root;
    }
}
