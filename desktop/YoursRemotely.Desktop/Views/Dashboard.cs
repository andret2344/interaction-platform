using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using YoursRemotely.Core;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed partial class ShellWindow
{
    private static WrapPanel Actions(params Control[] controls)
    {
        var row = new WrapPanel { Margin = new Thickness(-4, -4) };
        foreach (var item in controls)
        {
            item.Margin = new Thickness(4);
            row.Children.Add(item);
        }
        return row;
    }

    private delegate Task<Control> LoadView(Enrollment device, DeviceApi api, CancellationToken token);

    // Keep requests tied to their originating session and visual tree. A late read cannot replace another page.
    private Control AccountView(LoadView load)
    {
        var slot = new ContentControl();
        var device = _host.Device;
        if (device == null || !_host.Attached) return _ui.Note(L("Sign in first.", "Najpierw się zaloguj."));
        CancellationTokenSource? active = null;
        void Cancel()
        {
            active?.Cancel();
            active?.Dispose();
            active = null;
        }
        async Task Read()
        {
            if (!slot.IsLoaded || _host.Device != device || !_host.Attached) return;
            Cancel();
            active = new CancellationTokenSource();
            var token = active.Token;
            slot.Content = _ui.Note(L("Loading…", "Wczytywanie…"));
            try
            {
                var response = await load(device, _host.ApiFor(device), token);
                if (!token.IsCancellationRequested && _host.Device == device && _host.Attached && slot.IsLoaded)
                    slot.Content = response;
            }
            catch (Exception e) when (e is OperationCanceledException or HttpRequestException or ServiceException
                or InvalidDataException or IOException or System.Text.Json.JsonException or ObjectDisposedException)
            {
                if (token.IsCancellationRequested || !slot.IsLoaded || _host.Device != device) return;
                slot.Content = Stack(8, _ui.Note(L("Couldn’t refresh this section.", "Nie udało się odświeżyć tej sekcji.")),
                    ActionButton(L("Try again", "Spróbuj ponownie"), Read, "soft"));
            }
        }
        slot.Loaded += (_, _) => Dispatcher.UIThread.Post(() => _host.Run(Read));
        slot.Unloaded += (_, _) => Cancel();
        return slot;
    }

    private void Panel(string title, Control content)
    {
        _inPanel = true;
        _host.Alert(null);
        _body.Content = Stack(14, ResponsiveColumns("*,Auto", 10, 390, _ui.Title(title, 20),
            _ui.Button(L("Back", "Wróć"), () => Navigate(_page), "flat")), content);
        _scroll.ScrollToHome();
    }

    private void Panel(string title, LoadView load) => Panel(title, AccountView(load));

    private Button Commit(Enrollment device, string label, Func<DeviceApi, Task> save,
        string style = "primary", Action? success = null) =>
        ActionButton(label, async () =>
        {
            var current = _body.Content;
            await save(_host.ApiFor(device));
            if (_host.Device != device || !_host.Attached || _host.Exiting || _body.Content != current) return;
            if (success == null) Navigate(_page);
            else success();
        }, style);

    private void Confirm(Enrollment device, string title, string details, Func<DeviceApi, Task> save) =>
        Panel(title, _ui.Card(Stack(14, _ui.Text(details),
            Commit(device, L("Confirm", "Potwierdź"), save, "danger"))));

    private string When(long time) => DateTimeOffset.FromUnixTimeSeconds(time).ToLocalTime()
        .ToString("g", System.Globalization.CultureInfo.GetCultureInfo(_prefs.Locale == "pl" ? "pl-PL" : "en-GB"));

    private string KindLabel(string kind) => _host.Catalog.Interactions.TryGetValue(kind, out var item)
        ? item.Title.In(_prefs.Locale) : L("Unsupported interaction", "Nieobsługiwana interakcja");

    private string ScopeSummary(string[] kinds) => kinds.Length == 0 ? L("No access", "Brak dostępu")
        : string.Join(", ", kinds.Select(KindLabel));

    private Control Dashboard()
    {
        var device = _host.Device!;
        if (!_host.Attached)
            return _ui.Card(Stack(14, _ui.Title(L("Signed out", "Wylogowano")),
                _ui.Text(L("Sign in to connect this computer again.", "Zaloguj się, aby ponownie połączyć komputer.")),
                _ui.Button(L("Reconnect", "Połącz ponownie"), () => _host.Run(() => _host.Disconnect(false)), "primary")));

        var state = _host.Paused ? L("Interactions are paused.", "Interakcje wstrzymane.")
            : _host.Availability.Current is "dnd" or "offline" ? L("Incoming interactions are off.", "Odbieranie interakcji jest wyłączone.")
            : _host.EffectivePermissions.Length == 0 ? L("No one can start interactions here yet.", "Nikt jeszcze nie może uruchamiać tu interakcji.")
            : _host.LinksOff ? L("Open Links suspended", "Otwarte linki wstrzymane")
            : L("Open Links enabled", "Otwarte linki włączone");
        var machine = Columns("Auto,*", 12, _ui.Icon("desktop", _ui.Muted, 22),
            Stack(5, _ui.Title(_host.Client?.Gate.ServerLabel ?? device.Label, 19), _ui.Note(state)));
        var setup = _host.EffectivePermissions.Length == 0;
        var tools = Actions(
            _ui.Button(L("Invite a friend", "Zaproś znajomego"), () => NewInvitation(null), "primary", "people"),
            _ui.Button(L("New Open Link", "Nowy otwarty link"), NewOpenLink, "accent", "link"),
            _ui.Button(L("Review permissions", "Sprawdź uprawnienia"), () => Navigate("permissions"), setup ? "accent" : "flat", "permissions"));
        var home = Stack(18, ResponsiveColumns("*,Auto", 12, 482, machine, AvailabilityPicker()), tools);
        if (_host.Active != 0)
        {
            var activity = Stack(9, _ui.Title(L("Happening now", "Teraz"), 17));
            foreach (var effect in _host.ActiveEffects)
            {
                var actions = Actions();
                if (effect.Kind == "keyboard_mess" || effect.Surface?.CanFocusEffect == true)
                    actions.Children.Add(_ui.Button(L("Show", "Pokaż"), effect.ShowHere, "accent"));
                actions.Children.Add(_ui.Button(L("Dismiss", "Zamknij"), effect.Cancel, "stop"));
                activity.Children.Add(ResponsiveColumns("*,Auto", 9, 448,
                    Columns("Auto,*", 10, _ui.Icon(Playground.IconFor(effect.Kind), _ui.Accent, 17), _ui.Text(effect.Summary)), actions));
            }
            home.Children.Add(_ui.Card(activity, 16));
        }
        home.Children.Add(AccountView(async (d, api, ct) =>
        {
            var contacts = api.ContactsAsync(d, ct);
            var groups = api.GroupsAsync(d, ct);
            await Task.WhenAll(contacts, groups);
            var friends = Stack(10, _ui.Title(L("Friends", "Znajomi"), 17));
            var team = Stack(10, _ui.Title(L("Groups", "Grupy"), 17));
            var people = (await contacts).Connections.Where(c => c.Status != "sent")
                .OrderByDescending(c => c.Status == "received").ThenByDescending(c => c.Online).Take(3).ToArray();
            if (people.Length == 0) friends.Children.Add(_ui.Note(L("Use an invitation to connect.", "Wyślij zaproszenie, aby się połączyć.")));
            foreach (var contact in people)
                friends.Children.Add(_ui.Button("@" + contact.Handle + "  ·  " + Presence(contact),
                    () => FriendDetails(contact.Id), "flat"));
            friends.Children.Add(_ui.Button(L("All contacts", "Wszystkie kontakty"), () => Navigate("people"), "accent"));
            var list = (await groups).Groups;
            if (list.Length == 0) team.Children.Add(_ui.Note(L("Start a group with people you know.", "Utwórz grupę ze znajomymi.")));
            foreach (var group in list.Take(3))
                team.Children.Add(_ui.Button(group.Label, () => GroupDetails(group.Id), "flat"));
            team.Children.Add(_ui.Button(L("Create group", "Utwórz grupę"), () => NewGroup(d), "accent"));
            return ResponsiveColumns("*,*", 18, 510, friends, team);
        }));
        return home;
    }
}
