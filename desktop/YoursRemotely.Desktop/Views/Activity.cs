using Avalonia.Controls;
using YoursRemotely.Core;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed partial class ShellWindow
{
    private string ActivityStatus(string status) => status switch
    {
        "executing" => L("In progress", "W toku"),
        "completed" => L("Completed", "Ukończono"),
        "cancelled" => L("Cancelled", "Anulowano"),
        "expired" => L("Expired", "Wygasło"),
        "rejected" => L("Blocked", "Zablokowano"),
        _ => L("Starting", "Uruchamianie"),
    };

    private async Task<Control> Activity(Enrollment device, DeviceApi api, CancellationToken ct)
    {
        var feed = await api.ActivityAsync(device, ct);
        var page = Stack(14, Actions(_ui.Button(L("Refresh", "Odśwież"), () => Navigate("activity"), "accent"),
            _ui.Button(L("Friends and invitations", "Znajomi i zaproszenia"), () => Navigate("people"), "soft", "people"),
            _ui.Button(L("Notification settings", "Ustawienia powiadomień"), NotificationSettings, "flat")));
        var interactions = Stack(16, _ui.Title(L("Recent interactions", "Ostatnie interakcje"), 18));
        if (feed.Interactions.Length == 0) interactions.Children.Add(_ui.Note(L("No interactions yet.", "Brak interakcji.")));
        foreach (var item in feed.Interactions.Take(15))
        {
            var who = (item.GuestId == null ? "@" : L("Guest · ", "Gość · ")) + item.Peer;
            var incoming = item.Direction == "incoming";
            var state = ActivityStatus(item.Status);
            var details = Stack(4, _ui.Title(KindLabel(item.Kind) + " · " + state, 15),
                _ui.Note((incoming ? L("From ", "Od ") : L("To ", "Do ")) + who + " · " + When(item.CreatedAt)));
            var actions = Actions();
            if (item.Status is "requested" or "accepted" or "executing")
                actions.Children.Add(Commit(device, L("Cancel", "Anuluj"), service => service.CancelSentAsync(device, item.Id), "stop"));
            if (incoming)
            {
                actions.Children.Add(_ui.Button(L("Report", "Zgłoś"), () => Report(device, item), "soft"));
                if (item.GuestId == null && item.Peer != null)
                    actions.Children.Add(_ui.Button(L("Block", "Zablokuj"), () => Block(device, item.Peer), "flat"));
            }
            interactions.Children.Add(ResponsiveColumns("*,Auto", 10, 555, details, actions));
        }

        var events = Stack(12, _ui.Title(L("Account and invitations", "Konto i zaproszenia"), 18));
        foreach (var item in feed.Audit.Take(12))
            events.Children.Add(ResponsiveColumns("*,Auto", 8, 460, _ui.Text(item.Label(_prefs.Locale)), _ui.Note(When(item.OccurredAt))));
        if (events.Children.Count == 1) events.Children.Add(_ui.Note(L("No new account events.", "Brak nowych zdarzeń na koncie.")));
        page.Children.Add(_ui.Card(events));
        page.Children.Add(_ui.Card(interactions));
        page.Children.Add(_ui.Button(L("Full history in the browser", "Pełna historia w przeglądarce"), () => Web("/activity"), "flat", "arrow"));
        return page;
    }

    private void Report(Enrollment device, ActivityItem item)
    {
        var keys = new[] { "spam", "harassment", "unsafe", "other" };
        var guest = item.GuestId != null;
        var reason = new ComboBox
        {
            ItemsSource = new[] { "Spam", L("Harassment", "Nękanie"), L("Unsafe content", "Niebezpieczne treści"), L("Other", "Inne") },
            SelectedIndex = 0,
        };
        var actions = Stack(10);
        Button Send(string label, ReportProtection choice, string style, string receipt) =>
            Commit(device, label, async service =>
            {
                actions.IsEnabled = false;
                try { await service.ReportAsync(device, item.Id, keys[reason.SelectedIndex], choice); }
                finally { actions.IsEnabled = true; }
            }, style, () => { Navigate(_page); _host.Alert(receipt); });
        actions.Children.Add(guest
            ? Send(L("Report and revoke link", "Zgłoś i cofnij link"), ReportProtection.RevokeLink, "danger",
                L("Report saved. The link can no longer be used.", "Zapisano zgłoszenie. Link już nie działa."))
            : Send(L("Report and block sender", "Zgłoś i zablokuj nadawcę"), ReportProtection.BlockSender, "danger",
                L("Report saved. Sender blocked.", "Zapisano zgłoszenie. Nadawca jest zablokowany.")));
        actions.Children.Add(Send(L("Report only", "Tylko zgłoś"), ReportProtection.None, "soft",
            L("Report saved. No further access was blocked.", "Zapisano zgłoszenie bez dodatkowych blokad.")));
        Panel(L("Report abuse", "Zgłoś nadużycie"), _ui.Card(Stack(12,
            _ui.Title(KindLabel(item.Kind) + " · " + When(item.CreatedAt), 17),
            _ui.Text((guest ? L("Open Link · ", "Otwarty link · ") : "@") + item.Peer),
            _ui.Field(L("Reason", "Powód"), reason),
            _ui.Note(L("The report saves the reason and references for review without copying content. It stops this interaction and its visit or flow.",
                "Zapiszemy powód i identyfikatory do sprawdzenia bez kopiowania treści. Zatrzymamy interakcję oraz powiązaną wizytę lub scenariusz.")),
            _ui.Text(guest
                ? L("A report alone does not prevent another visit. Revoking this link permanently ends access for everyone using it.",
                    "Samo zgłoszenie nie zapobiega kolejnej wizycie. Cofnięcie linku na stałe odbierze dostęp wszystkim osobom, które z niego korzystają.")
                : L("A report alone does not prevent new requests. Blocking ends your friendship and shared permissions. It cannot stop anonymous visits.",
                    "Samo zgłoszenie nie zapobiega kolejnym prośbom. Blokada usuwa znajomość i wzajemne uprawnienia. Nie powstrzyma anonimowych wizyt.")),
            actions)));
    }

    private void NotificationSettings()
    {
        var checks = new List<Control>();
        foreach (var (kind, module) in _host.Catalog.Interactions)
        {
            if (kind is "sound" or "keyboard_mess") continue;
            checks.Add(Setting(module.Title.In(_prefs.Locale), !_prefs.MutedKinds.Contains(kind), enabled =>
            {
                if (enabled) _prefs.MutedKinds.Remove(kind);
                else _prefs.MutedKinds.Add(kind);
            }));
        }
        Panel(L("Interaction notifications", "Powiadomienia o interakcjach"), _ui.Card(Stack(14,
            Setting(L("Desktop notifications", "Powiadomienia systemowe"), _prefs.Notifications, value => _prefs.Notifications = value),
            _ui.Note(L("Choose when the tray shows a notification. Muted interactions still run. Status and emergency controls stay visible.",
                "Wybierz powiadomienia w zasobniku. Wyciszone interakcje nadal działają. Stan i przyciski bezpieczeństwa pozostają widoczne.")),
            ResponsiveGrid("*,*", 15, 3, 400, checks.ToArray()))));
    }

    private void Devices() => Panel(L("Devices and sessions", "Urządzenia i sesje"), async (device, api, ct) =>
    {
        var profile = await api.ProfileAsync(device, ct);
        var page = Stack(14, _ui.Title("@" + profile.Handle, 17));
        foreach (var entry in profile.Devices.OrderByDescending(row => row.Id == device.Id))
        {
            var state = entry.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ? L("Expired", "Wygasło")
                : entry.Stopped ? L("Stopped", "Zatrzymano") : _host.Availability.Label(entry.Availability);
            var view = Stack(9, _ui.Title(entry.Label, 17), _ui.Note(state + " · " + ScopeSummary(entry.Permissions)));
            if (entry.LinksBlocked && !entry.Stopped)
                view.Children.Add(_ui.Note(L("Open Links suspended on this computer.", "Otwarte linki są wstrzymane na tym komputerze.")));
            if (entry.Id == device.Id)
            {
                var name = new TextBox { MaxLength = 60, Text = entry.Label };
                view.Children.Add(_ui.Field(L("This computer", "Ten komputer"), name));
                view.Children.Add(Commit(device, L("Rename computer", "Zmień nazwę"), service =>
                    service.UpdateLabelAsync(device, name.Text?.Trim() ?? "", entry.Permissions), "accent", Devices));
            }
            else view.Children.Add(_ui.Button(L("Remove device", "Usuń urządzenie"), () =>
                Confirm(device, L("Remove device", "Usuń urządzenie"),
                    entry.Label + " · " + L("This signs it out and removes its permissions, links and history.",
                        "Wylogujesz urządzenie i usuniesz jego uprawnienia, linki oraz historię."),
                    service => service.RemoveAsync(device, AccountItem.Device, entry.Id)), "stop"));
            page.Children.Add(_ui.Card(view));
        }
        if (profile.Sessions.Length > 0) page.Children.Add(_ui.Title(L("Browsers", "Przeglądarki"), 18));
        foreach (var session in profile.Sessions)
            page.Children.Add(_ui.Card(ResponsiveColumns("*,Auto", 10, 455, Stack(4, _ui.Text(session.Label), _ui.Note(When(session.CreatedAt))),
                Commit(device, L("End session", "Zakończ sesję"), service => service.RemoveAsync(device, AccountItem.Session, session.Id), "stop"))));
        return page;
    });
}
