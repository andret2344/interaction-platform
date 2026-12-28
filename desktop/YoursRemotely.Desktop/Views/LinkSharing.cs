using Avalonia.Controls;
using Avalonia.Input.Platform;
using YoursRemotely.Core;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed partial class ShellWindow
{
    private (Control View, Func<int?> Read) Lifetime(bool link)
    {
        var items = new List<(string Caption, int? Seconds)>
        {
            (L("1 hour", "1 godzina"), 3600), (L("1 day", "1 dzień"), 86400),
            (L("7 days", "7 dni"), 604800), (L("30 days", "30 dni"), 2592000),
        };
        if (link) items.Add((L("Never", "Nigdy"), null));
        var selection = new ComboBox { ItemsSource = items.Select(i => i.Caption).ToArray(), SelectedIndex = 0 };
        return (_ui.Field(L("Expires after", "Wygasa po"), selection),
            () => selection.SelectedIndex is var index && index >= 0 ? items[index].Seconds : throw new ServiceException("invalid_input", 422));
    }

    private void NewInvitation(SharedGroup? group)
    {
        var device = _host.Device;
        if (device == null || !_host.Attached) return;
        var title = group == null ? L("Friend Link", "Link do znajomych") : L("Group Link", "Link do grupy");
        var description = group == null
            ? L("After accepting, you’ll be friends. Interaction permissions stay off.", "Po przyjęciu zaproszenia zostaniecie znajomymi. Uprawnienia do interakcji pozostaną wyłączone.")
            : L("Invite people to ", "Zaproś osoby do grupy ") + group.Label +
                L(". Joining gives no interaction permissions.", ". Dołączenie nie przyznaje uprawnień do interakcji.");
        Panel(title, LinkEditor(device, group?.Label ?? title, description, group?.Id));
    }

    private void NewOpenLink() => Panel(L("New Open Link", "Nowy otwarty link"), async (device, api, ct) =>
    {
        var profile = await api.ProfileAsync(device, ct);
        var available = AvailableTypes(profile);
        if (available.Length == 0) return NoTypes();
        if (_host.LinksOff || _host.Paused)
            return _ui.Card(Stack(12, _ui.Text(L("Open Links are suspended.", "Otwarte linki są wstrzymane.")),
                _ui.Button(L("Open Safety Center", "Otwórz Bezpieczeństwo"), () => Navigate("safety"), "accent")));
        var scope = ScopeEditor(available, [], (await api.PresetsAsync(device, ct)).Presets);
        return LinkEditor(device, L("My guests", "Moi goście"),
            L("Anyone with the link can start the selected interactions on this computer automatically, from a browser. Share a PIN separately.",
                "Każdy z linkiem może automatycznie uruchamiać wybrane interakcje na tym komputerze z przeglądarki. PIN przekaż osobno."),
            scope: scope, revision: profile.SafetyRevision);
    });

    private Control LinkEditor(Enrollment device, string name, string description, string? group = null,
        ScopeForm? scope = null, long revision = 0)
    {
        var label = new TextBox { Text = name, MaxLength = 60 };
        var lifetime = Lifetime(true);
        var uses = new TextBox { Text = "1", MaxLength = 4, PlaceholderText = L("Unlimited", "Bez limitu") };
        var pin = new TextBox { PasswordChar = '●', MaxLength = 10, PlaceholderText = L("4–10 digits", "4–10 cyfr") };
        var form = Stack(12, _ui.Text(description), _ui.Field(L("Link label", "Nazwa linku"), label),
            ResponsiveColumns("*,*", 10, 420, lifetime.View, _ui.Field(L("Total uses", "Liczba użyć"), uses)),
            _ui.Note(L("Enter 1–1,000 or leave blank for unlimited uses.", "Wpisz liczbę od 1 do 1000 lub zostaw puste pole, aby nie ograniczać liczby użyć.")));
        if (scope != null)
        {
            form.Children.Add(_ui.Field(L("PIN (optional)", "PIN (opcjonalnie)"), pin));
            form.Children.Add(scope.View);
        }
        string? issued = null;
        form.Children.Add(Commit(device, L("Create link", "Utwórz link"), async service =>
        {
            var limit = uses.Text?.Trim() ?? "";
            int? maximum = limit == "" ? null : int.TryParse(limit, out var n) && n is >= 1 and <= 1000
                ? n : throw new ServiceException("invalid_input", 422);
            var title = label.Text?.Trim() ?? "";
            var expires = lifetime.Read();
            issued = scope == null
                ? await service.IssueInvitationAsync(device, group, title, expires, maximum)
                : await service.IssueOpenLinkAsync(device, title, scope.Read(), revision, expires, maximum, pin.Text);
            pin.Clear();
        }, success: () => ShowLink(issued!)));
        return _ui.Card(form);
    }

    private void ShowLink(string url)
    {
        var value = new TextBox { Text = url, IsReadOnly = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var status = _ui.Note(L("Copy it now. You can revoke it later in Links.", "Skopiuj teraz. Później możesz cofnąć dostęp w sekcji Linki."));
        Panel(L("Your link is ready", "Link jest gotowy"), _ui.Card(Stack(15,
            _ui.Field(L("Private link", "Prywatny link"), value), status,
            Actions(ActionButton(L("Copy link", "Kopiuj link"), async () =>
            {
                if (Clipboard == null) return;
                await Clipboard.SetTextAsync(url);
                status.Text = L("Copied. Share it only with people you trust.", "Skopiowano. Udostępniaj tylko zaufanym osobom.");
            }), _ui.Button(L("Done", "Gotowe"), () => Navigate("links"))))));
    }

    private string LinkState(string state) => state switch
    {
        "active" => L("Active", "Aktywny"),
        "disabled" => L("Disabled", "Wyłączony"),
        "expired" => L("Expired", "Wygasł"),
        "revoked" => L("Revoked", "Unieważniony"),
        _ => L("Used up", "Wykorzystany"),
    };

    private string Limits(long? expiry, int used, int? limit) =>
        (expiry.HasValue ? L("Until ", "Do ") + When(expiry.Value) : L("No expiry", "Bez terminu ważności")) +
        " · " + L("Uses ", "Użycia ") + used + " / " + (limit?.ToString() ?? "∞");

    private async Task<Control> ManageLinks(Enrollment device, DeviceApi api, CancellationToken ct)
    {
        var invitations = api.InvitationsAsync(device, ct);
        var links = api.LinksAsync(device, ct);
        await Task.WhenAll(invitations, links);
        var data = await links;
        var page = Stack(14, Actions(_ui.Button(L("New Open Link", "Nowy otwarty link"), NewOpenLink, "primary", "link"),
            _ui.Button(L("Friend Link", "Link do znajomych"), () => NewInvitation(null), "accent", "people"),
            _ui.Button(L("Refresh", "Odśwież"), () => Navigate("links"), "flat")));
        page.Children.Add(_ui.Title(L("Open Links on this computer", "Otwarte linki na tym komputerze"), 18));
        if (_host.LinksOff || _host.Paused)
            page.Children.Add(_ui.Badge(L("Guest access suspended", "Dostęp gości wstrzymany"), _ui.Danger, _ui.DangerSoft));
        var own = data.Links.Where(l => l.DeviceId == device.Id).ToArray();
        if (own.Length == 0) page.Children.Add(_ui.Note(L("No current Open Links.", "Brak bieżących otwartych linków.")));
        foreach (var link in own)
        {
            var details = Stack(8, _ui.Title(link.Label, 17), _ui.Text(ScopeSummary(link.Permissions)),
                _ui.Note(LinkState(link.State) + " · " + Limits(link.ExpiresAt, link.Uses, link.MaxUses)));
            var actions = Actions();
            if (link.State == "active") actions.Children.Add(Commit(device, L("Disable", "Wyłącz"),
                service => service.ChangeLinkAsync(device, link.Id, false, data.SafetyRevision), "accent"));
            if (link.State == "disabled") actions.Children.Add(Commit(device, L("Enable", "Włącz"),
                service => service.ChangeLinkAsync(device, link.Id, true, data.SafetyRevision)));
            if (link.ActiveGuests > 0) actions.Children.Add(_ui.Button(L("Guest sessions", "Sesje gości"), () => Visits(link)));
            actions.Children.Add(_ui.Button(L("Revoke link", "Unieważnij link"), () => Confirm(device, L("Revoke link", "Unieważnij link"),
                link.Label + " · " + L("All visits through this link will end.", "Wszystkie wizyty z tego linku zostaną zakończone."),
                service => service.RemoveAsync(device, AccountItem.Link, link.Id)), "stop"));
            details.Children.Add(actions);
            page.Children.Add(_ui.Card(details, 17));
        }
        var others = data.Links.Where(l => l.DeviceId != device.Id && l.State is "active" or "disabled").ToArray();
        if (others.Length > 0)
        {
            var profile = await api.ProfileAsync(device, ct);
            var expired = profile.Devices.Where(d => d.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                .Select(d => d.Id).ToHashSet();
            var detached = others.Where(l => expired.Contains(l.DeviceId)).ToArray();
            if (detached.Length > 0)
            {
                page.Children.Add(_ui.Title(L("Links awaiting a computer", "Linki oczekujące na komputer"), 18));
                page.Children.Add(_ui.Note(L("The previous sign-in expired. These links keep their original limits.",
                    "Poprzednia sesja komputera wygasła. Linki zachowują swoje limity.")));
            }
            foreach (var link in detached)
            {
                var details = Stack(8, _ui.Title(link.Label, 17), _ui.Text(ScopeSummary(link.Permissions)),
                    _ui.Note(LinkState(link.State) + " · " + Limits(link.ExpiresAt, link.Uses, link.MaxUses)));
                var assign = _ui.Button(L("Use on this computer", "Użyj na tym komputerze"), () =>
                    AssignLink(device, link, data.SafetyRevision, AvailableTypes(profile)), "accent");
                var remove = _ui.Button(L("Revoke link", "Unieważnij link"), () => Confirm(device,
                    L("Revoke link", "Unieważnij link"), link.Label, service => service.RemoveAsync(device, AccountItem.Link, link.Id)), "stop");
                details.Children.Add(Actions(assign, remove));
                page.Children.Add(_ui.Card(details, 17));
            }
        }
        page.Children.Add(_ui.Title(L("Friend and Group Links", "Linki do znajomych i grup"), 18));
        var invites = (await invitations).Invitations;
        if (invites.Length == 0) page.Children.Add(_ui.Note(L("You can create Group Links in People.", "Linki do grup tworzysz w Kontaktach.")));
        foreach (var invite in invites.Where(i => i.State == "active").Concat(invites.Where(i => i.State != "active").Take(10)))
        {
            var kind = invite.Kind == "friend" ? L("Friend", "Znajomy") : L("Group", "Grupa");
            var details = Stack(6, _ui.Title(invite.Label, 16), _ui.Note(kind + " · @" + invite.Handle + " · " + LinkState(invite.State)),
                _ui.Note(Limits(invite.ExpiresAt, invite.Uses, invite.MaxUses)));
            if (invite.State == "active") details.Children.Add(_ui.Button(L("Revoke invitation", "Unieważnij zaproszenie"), () =>
                Confirm(device, L("Revoke invitation", "Unieważnij zaproszenie"), invite.Label,
                    service => service.RemoveAsync(device, AccountItem.Invitation, invite.Id)), "stop"));
            page.Children.Add(_ui.Card(details, 16));
        }
        page.Children.Add(_ui.Button(L("More link controls on the web", "Więcej ustawień linków w przeglądarce"), () => Web("/links"), "flat", "arrow"));
        return page;
    }

    private void AssignLink(Enrollment device, GuestLink link, long revision, string[] allowed)
    {
        var section = Stack(12, _ui.Title(link.Label, 18), _ui.Text(ScopeSummary(link.Permissions)),
            _ui.Note(LinkState(link.State) + " · " + Limits(link.ExpiresAt, link.Uses, link.MaxUses)));
        var missing = link.Permissions.Except(allowed).ToArray();
        if (missing.Length > 0)
        {
            section.Children.Add(_ui.Note(L("First allow these types on this computer.", "Najpierw zezwól na te typy na tym komputerze.")));
            section.Children.Add(_ui.Text(ScopeSummary(missing)));
            section.Children.Add(_ui.Button(L("Open permissions", "Otwórz uprawnienia"), () => Navigate("permissions"), "accent"));
        }
        else
        {
            section.Children.Add(_ui.Text(L("When active, this link lets guests start these interactions automatically on this computer. Current visits will end. The URL, PIN and limits stay the same.",
                "Aktywny link pozwoli gościom automatycznie uruchamiać te interakcje na tym komputerze. Bieżące sesje gości się zakończą. Link, PIN i limity pozostaną bez zmian.")));
            section.Children.Add(Commit(device, L("Assign link", "Przypisz link"),
                service => service.AssignOpenLinkAsync(device, link, revision)));
        }
        Panel(L("Use on this computer", "Użyj na tym komputerze"), _ui.Card(section));
    }

    private void Visits(GuestLink link) => Panel(L("Guest sessions", "Sesje gości"), async (device, api, ct) =>
    {
        var list = Stack(12, _ui.Title(link.Label, 17));
        var visits = (await api.VisitsAsync(device, link.Id, ct)).Visits;
        if (visits.Length == 0) list.Children.Add(_ui.Note(L("No open visits.", "Brak aktywnych wizyt.")));
        foreach (var visit in visits)
            list.Children.Add(ResponsiveColumns("*,Auto", 10, 430, _ui.Text(When(visit.CreatedAt) + " · #" + visit.Id[^6..]),
                Commit(device, L("End visit", "Zakończ wizytę"), service =>
                    service.RemoveAsync(device, AccountItem.Visit, visit.Id), "stop")));
        return _ui.Card(list);
    });
}
