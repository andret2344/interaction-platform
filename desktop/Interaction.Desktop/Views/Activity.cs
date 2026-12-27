using Avalonia.Controls;
using Interaction.Core;
using static Interaction.Desktop.Views.Design;

namespace Interaction.Desktop.Views;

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
        foreach (var item in feed.Audit.Where(e => EventLabel(e.Event) != null).Take(12))
            events.Children.Add(ResponsiveColumns("*,Auto", 8, 460, _ui.Text(EventLabel(item.Event)!), _ui.Note(When(item.OccurredAt))));
        if (events.Children.Count == 1) events.Children.Add(_ui.Note(L("No new account events.", "Brak nowych zdarzeń na koncie.")));
        page.Children.Add(_ui.Card(events));
        page.Children.Add(_ui.Card(interactions));
        page.Children.Add(_ui.Button(L("Full history in the browser", "Pełna historia w przeglądarce"), () => Web("/activity"), "flat", "arrow"));
        return page;
    }

    private string? EventLabel(string key) => key switch
    {
        "registered" => L("Account created", "Utworzono konto"),
        "signed_in" => L("Browser sign-in", "Logowanie w przeglądarce"),
        "session_revoked" => L("Session ended", "Zakończono sesję"),
        "device_enrolled" => L("New computer connected", "Połączono nowy komputer"),
        "device_revoked" => L("Computer disconnected", "Rozłączono komputer"),
        "device_updated" => L("Computer settings changed", "Zmieniono ustawienia komputera"),
        "password_changed" or "password_reset" => L("Password changed", "Zmieniono hasło"),
        "recovery_requested" => L("Password recovery requested", "Prośba o odzyskanie hasła"),
        "verification_requested" => L("Email verification requested", "Prośba o potwierdzenie adresu"),
        "email_verified" => L("Email verified", "Potwierdzono adres"),
        "emergency_stop" => L("Emergency stop", "Zatrzymano wszystko"),
        "signed_out_all" => L("Signed out everywhere", "Wylogowano ze wszystkich urządzeń"),
        "invitation_received" => L("New friend invitation", "Nowe zaproszenie do znajomych"),
        "invitation_link_used" => L("Invitation link used", "Użyto linku zaproszenia"),
        "invitation_accepted" => L("Friend invitation accepted", "Przyjęto zaproszenie do znajomych"),
        "group_joined" => L("Joined a group", "Dołączono do grupy"),
        "group_member_joined" => L("A new group member joined", "Do grupy dołączyła nowa osoba"),
        "group_role_changed" => L("Group role changed", "Zmieniono rolę w grupie"),
        "group_member_left" => L("A member left the group", "Osoba opuściła grupę"),
        "permission_given" or "group_permission_given" => L("Access granted", "Przyznano dostęp"),
        "permission_received" or "group_permission_received" => L("New permission received", "Otrzymano nowe uprawnienie"),
        "permission_revoked" or "group_permission_revoked" => L("Access withdrawn", "Cofnięto dostęp"),
        "interaction_reported" => L("Report received", "Przyjęto zgłoszenie"),
        "link_created" => L("Open Link created", "Utworzono otwarty link"),
        "link_revoked" => L("Open Link revoked", "Unieważniono otwarty link"),
        "blocked" => L("User blocked", "Zablokowano użytkownika"),
        _ => null,
    };

    private void Report(Enrollment device, ActivityItem item)
    {
        var keys = new[] { "spam", "harassment", "unsafe", "other" };
        var reason = new ComboBox
        {
            ItemsSource = new[] { "Spam", L("Harassment", "Nękanie"), L("Unsafe content", "Niebezpieczne treści"), L("Other", "Inne") },
            SelectedIndex = 0,
        };
        Panel(L("Report abuse", "Zgłoś nadużycie"), _ui.Card(Stack(12,
            _ui.Title(KindLabel(item.Kind) + " · " + When(item.CreatedAt), 17),
            _ui.Field(L("Reason", "Powód"), reason),
            _ui.Note(L("This records your reason without copying any content and stops the interaction and its visit or flow.",
                "Zapiszemy powód bez kopiowania treści i zatrzymamy interakcję oraz powiązaną wizytę lub scenariusz.")),
            Commit(device, L("Send report", "Wyślij zgłoszenie"),
                service => service.ReportAsync(device, item.Id, keys[reason.SelectedIndex]), "danger"))));
    }

    private void NotificationSettings()
    {
        var checks = new List<Control>();
        foreach (var (kind, module) in _host.Catalog.Interactions)
        {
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
            var state = entry.Stopped ? L("Stopped", "Zatrzymano") : _host.Availability.Label(entry.Availability);
            var view = Stack(9, _ui.Title(entry.Label, 17), _ui.Note(state + " · " + ScopeSummary(entry.Permissions)));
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
