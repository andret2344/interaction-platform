using Avalonia.Controls;
using YoursRemotely.Core;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed partial class ShellWindow
{
    private string Presence(Contact friend) => friend.Status switch
    {
        "sent" => L("Invitation sent", "Wysłano zaproszenie"),
        "received" => L("Invitation", "Zaproszenie"),
        _ => friend.Online ? "Online" : "Offline",
    };

    private async Task<Control> People(Enrollment device, DeviceApi api, CancellationToken ct)
    {
        var contacts = api.ContactsAsync(device, ct);
        var groups = api.GroupsAsync(device, ct);
        await Task.WhenAll(contacts, groups);
        var list = (await contacts).Connections;
        var page = Stack(14, Actions(_ui.Button(L("Friend Link", "Link do znajomych"), () => NewInvitation(null), "primary", "link"),
            _ui.Button(L("Create group", "Utwórz grupę"), () => NewGroup(device), "accent"),
            _ui.Button(L("Refresh", "Odśwież"), () => Navigate("people"), "flat")));
        var people = Stack(12, _ui.Title(L("Friends", "Znajomi"), 18));
        var handle = new TextBox { MaxLength = 32, PlaceholderText = L("Friend’s handle", "Nazwa znajomego") };
        people.Children.Add(ResponsiveColumns("*,Auto", 10, 450, handle, Commit(device, L("Invite", "Zaproś"),
            service => service.InviteContactAsync(device, handle.Text?.Trim().TrimStart('@') ?? ""), "accent")));
        if (list.Length == 0) people.Children.Add(_ui.Note(L("Invite someone by link or handle.", "Wyślij zaproszenie linkiem lub wpisz nazwę użytkownika.")));
        foreach (var contact in list.OrderByDescending(c => c.Status == "received").ThenByDescending(c => c.Online))
        {
            people.Children.Add(ResponsiveColumns("*,Auto", 12, 400,
                Stack(4, _ui.Title(contact.DisplayName, 15), _ui.Note("@" + contact.Handle + "  ·  " + Presence(contact))),
                _ui.Button(contact.Status == "received" ? L("Review invitation", "Zobacz zaproszenie") :
                    L("View", "Zobacz"), () => FriendDetails(contact.Id), "soft")));
        }
        page.Children.Add(_ui.Card(people));
        var team = Stack(12, _ui.Title(L("Groups", "Grupy"), 18));
        if ((await groups).Groups.Length == 0) team.Children.Add(_ui.Note(L("Join with a Group Link or create a group.", "Dołącz przez link lub utwórz własną grupę.")));
        foreach (var group in (await groups).Groups)
            team.Children.Add(ResponsiveColumns("*,Auto", 12, 400,
                Stack(3, _ui.Title(group.Label, 15), _ui.Note(Role(group.Role))),
                _ui.Button(L("View group", "Zobacz grupę"), () => GroupDetails(group.Id))));
        page.Children.Add(_ui.Card(team));
        var blocked = (await contacts).Blocked;
        if (blocked.Length > 0)
        {
            var block = Stack(10, _ui.Title(L("Blocked", "Zablokowani"), 17));
            foreach (var entry in blocked)
                block.Children.Add(ResponsiveColumns("*,Auto", 10, 400, _ui.Text("@" + entry.Handle),
                    _ui.Button(L("Unblock", "Odblokuj"), () => Confirm(device, L("Unblock", "Odblokuj") + " @" + entry.Handle,
                        L("This won’t restore past permissions.", "Wcześniejsze uprawnienia nie zostaną przywrócone."),
                        service => service.RemoveAsync(device, AccountItem.Block, entry.Id)))));
            page.Children.Add(_ui.Card(block));
        }
        return page;
    }

    private void FriendDetails(string id) => Panel(L("Contact", "Kontakt"), async (device, api, ct) =>
    {
        var friend = (await api.ContactsAsync(device, ct)).Connections.FirstOrDefault(c => c.Id == id);
        if (friend == null) return _ui.Note(L("This contact is no longer available.", "Ten kontakt jest już niedostępny."));
        var name = "@" + friend.Handle;
        var intro = Stack(8, _ui.Title(friend.DisplayName), _ui.Note(name + "  ·  " + Presence(friend)));
        var page = Stack(12, _ui.Card(intro));
        if (friend.Status == "received")
        {
            intro.Children.Add(_ui.Note(L("Becoming friends gives no interaction permissions.", "Dodanie do znajomych nie przyznaje uprawnień do interakcji.")));
            intro.Children.Add(Actions(Commit(device, L("Accept invitation", "Przyjmij zaproszenie"), service => service.RespondAsync(device, id, true)),
                Commit(device, L("Decline", "Odrzuć"), service => service.RespondAsync(device, id, false), "soft")));
        }
        if (friend.Status == "friends")
        {
            intro.Children.Add(_ui.Button(L("Set access on this computer", "Ustaw dostęp do tego komputera"),
                () => GrantEditor(id, false), "primary", "permissions"));
            page.Children.Add(GrantList(device, friend.Grants, _ => name, false));
        }
        var end = friend.Status == "friends" ? L("Remove friend", "Usuń znajomego") : L("Withdraw invitation", "Wycofaj zaproszenie");
        var actions = Actions(_ui.Button(L("Block", "Zablokuj"), () => Block(device, friend.Handle), "stop"));
        if (friend.Status != "received")
            actions.Children.Add(_ui.Button(end, () => Confirm(device, end, name + " · " +
                L("This ends your connection and direct permissions.", "Zakończysz znajomość i usuniesz bezpośrednie uprawnienia."),
                service => service.RemoveAsync(device, AccountItem.Contact, id)), "flat"));
        page.Children.Add(actions);
        return page;
    });

    private void Block(Enrollment device, string handle) =>
        Confirm(device, L("Block", "Zablokuj") + " @" + handle,
            L("This stops shared interactions and removes access in both directions. Anonymous visitors are separate.",
                "Zatrzymasz wspólne interakcje i usuniesz dostęp w obu kierunkach. Goście anonimowi są obsługiwani oddzielnie."),
            service => service.BlockAsync(device, handle));

    private void NewGroup(Enrollment device)
    {
        var name = new TextBox { MaxLength = 60 };
        Panel(L("Create group", "Utwórz grupę"), _ui.Card(Stack(12, _ui.Field(L("Group name", "Nazwa grupy"), name),
            _ui.Note(L("Invite members after creating the group. Each person grants access separately.",
                "Po utworzeniu grupy zaproś członków. Każdy osobno nadaje uprawnienia.")),
            Commit(device, L("Create", "Utwórz"), service => service.CreateGroupAsync(device, name.Text?.Trim() ?? ""),
                success: () => Navigate("people")))));
    }

    private string Role(string role) => role switch
    {
        "owner" => L("Owner", "Właściciel"),
        "admin" => L("Admin", "Administrator"),
        _ => L("Member", "Członek"),
    };

    private void GroupDetails(string id) => Panel(L("Group", "Grupa"), async (device, api, ct) =>
    {
        var group = (await api.GroupsAsync(device, ct)).Groups.FirstOrDefault(g => g.Id == id);
        if (group == null) return _ui.Note(L("This group is unavailable.", "Grupa jest niedostępna."));
        var canInvite = group.Role is "owner" or "admin";
        var controls = Actions(_ui.Button(L("Group permissions", "Uprawnienia grupy"), () => GrantEditor(id, true), "accent", "permissions"));
        if (canInvite) controls.Children.Add(_ui.Button(L("Group Link", "Link do grupy"), () => NewInvitation(group), "primary", "link"));
        var content = Stack(12, _ui.Title(group.Label), controls);
        foreach (var user in group.Members)
        {
            var actions = Actions();
            void Manage(string caption, string action) => actions.Children.Add(_ui.Button(caption,
                () => Confirm(device, caption, "@" + user.Handle + " · " + group.Label,
                    service => service.ManageGroupAsync(device, id, user.Id, action))));
            if (!user.Self && group.Role == "owner")
            {
                if (user.Role == "member") Manage(L("Make admin", "Nadaj rolę administratora"), "admin");
                else Manage(L("Remove admin role", "Odbierz rolę administratora"), "member");
            }
            if (!user.Self && group.Role == "owner")
                Manage(L("Remove member", "Usuń z grupy"), "remove");
            if (!user.Self && user.Eligible) actions.Children.Add(_ui.Button(L("Block", "Zablokuj"), () => Block(device, user.Handle), "flat"));
            if (user.Self && group.Role != "owner") Manage(L("Leave group", "Opuść grupę"), "remove");
            content.Children.Add(ResponsiveColumns("*,Auto", 8, 600, Stack(3, _ui.Text("@" + user.Handle), _ui.Note(Role(user.Role))), actions));
        }
        var page = Stack(14, _ui.Card(content), GrantList(device, group.Grants, grant =>
            "@" + group.Members.FirstOrDefault(m => m.Id == grant.MemberId)?.Handle, true));
        if (group.Role == "owner") page.Children.Add(_ui.Button(L("Delete group", "Usuń grupę"), () =>
            Confirm(device, L("Delete group", "Usuń grupę"), group.Label + " · " +
                L("All group permissions and invitations will end.", "Wszystkie uprawnienia i zaproszenia tej grupy wygasną."),
                service => service.RemoveAsync(device, AccountItem.Group, id)), "stop"));
        return page;
    });

    private Control GrantList(Enrollment device, AccessGrant[] items, Func<AccessGrant,string> name, bool group)
    {
        var section = Stack(14, _ui.Title(L("Current access", "Bieżący dostęp"), 18));
        if (items.Length == 0) section.Children.Add(_ui.Note(L("No active permissions.", "Brak aktywnych uprawnień.")));
        foreach (var grant in items.OrderBy(g => g.Direction == "receive"))
        {
            var target = name(grant) + "  ·  " + grant.Label;
            var incoming = grant.Direction == "receive";
            var caption = incoming ? L("Receive from ", "Odbieraj od ") : L("Send to ", "Wyślij do ");
            var available = grant.Available ? _host.Availability.Label(grant.Availability) :
                L("Unavailable", "Niedostępny") + " · " + _host.Availability.Label(grant.Availability);
            var entry = Stack(6, _ui.Title(caption + target, 15), _ui.Text(ScopeSummary(grant.Allowed)),
                _ui.Note(available + " · " + L("Until ", "Do ") + When(grant.ExpiresAt)));
            var actions = Actions();
            if (!incoming)
            {
                var send = _ui.Button(L("Send interaction", "Wyślij interakcję"), () => Compose(device, target, grant), "primary", "arrow");
                send.IsEnabled = grant.Available && grant.Allowed.Any(_host.Catalog.Interactions.ContainsKey) && !_host.Paused;
                actions.Children.Add(send);
            }
            if (grant.AllowFlows) entry.Children.Add(_ui.Note(L("Flows allowed", "Scenariusze dozwolone")));
            actions.Children.Add(_ui.Button(L("Revoke access", "Cofnij dostęp"), () =>
                Confirm(device, L("Revoke access", "Cofnij dostęp"), caption + target + " · " + ScopeSummary(grant.Allowed),
                    api => api.RemoveAsync(device, group ? AccountItem.GroupGrant : AccountItem.Grant, grant.Id)), "stop"));
            entry.Children.Add(actions);
            section.Children.Add(entry);
        }
        return _ui.Card(section);
    }

    private void Compose(Enrollment device, string name, AccessGrant grant)
    {
        if (_host.Paused || !grant.Available) return;
        bool sending = false;
        void Submit(InteractionSpec spec) => _host.Run(async () =>
        {
            if (sending || _host.Paused || !_host.Attached) return;
            var form = _body.Content;
            sending = true;
            try
            {
                var result = await _host.ApiFor(device).SubmitAsync(device, grant.Id, spec);
                if (_host.Device != device || !_host.Attached || _body.Content != form) return;
                Panel(L("Sent", "Wysłano"), _ui.Card(Stack(12, _ui.Title(name, 17), _ui.Text(KindLabel(spec.Kind)),
                    Actions(Commit(device, L("Cancel interaction", "Anuluj interakcję"),
                        api => api.CancelSentAsync(device, result.Id), "stop"),
                        _ui.Button(L("Activity", "Aktywność"), () => Navigate("activity"), "accent")))));
            }
            finally { sending = false; }
        });
        Panel(L("Send interaction", "Wyślij interakcję"), new Playground(_host, new SendTarget(name, grant.Allowed, Submit)).Build());
    }
}
