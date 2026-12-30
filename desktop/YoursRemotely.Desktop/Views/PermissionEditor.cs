using Avalonia.Controls;
using YoursRemotely.Core;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed partial class ShellWindow
{
    private Control EffectWarnings(Dictionary<string, CheckBox> options)
    {
        var warnings = Stack(6);
        void Add(string kind, string note)
        {
            if (!options.TryGetValue(kind, out var option)) return;
            var text = _ui.Note(note);
            text.IsVisible = option.IsChecked == true;
            option.IsCheckedChanged += (_, _) => text.IsVisible = option.IsChecked == true;
            warnings.Children.Add(text);
        }
        Add("open_tab", L("Only allow people you trust. Websites open automatically and may see your IP address. Close tabs in the browser.",
            "Zezwól tylko zaufanym osobom. Strony otwierają się automatycznie i mogą poznać Twój adres IP. Karty zamykasz w przeglądarce."));
        Add("keyboard_mess", _host.Catalog.Interactions["keyboard_mess"].Description.In(_prefs.Locale));
        Add("image_overlay", _host.Catalog.Interactions["image_overlay"].Description.In(_prefs.Locale));
        return warnings;
    }

    private sealed record ScopeForm(Control View, Func<string[]> Read);

    private ScopeForm ScopeEditor(IEnumerable<string> allowed, string[] previous, Preset[] templates)
    {
        var options = _host.Catalog.Interactions.Where(pair => allowed.Contains(pair.Key)).ToDictionary(
            pair => pair.Key, pair => _ui.Check(pair.Value.Title.In(_prefs.Locale), previous.Contains(pair.Key)));
        var content = Stack(8, _ui.Title(L("Allowed interactions", "Dozwolone interakcje"), 16));
        string[] Selected() => options.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToArray();
        if (templates.Length > 0)
        {
            var buttons = Actions();
            var feedback = _ui.Note("");
            feedback.IsVisible = false;
            foreach (var template in templates)
            {
                var kinds = template.Permissions.Intersect(options.Keys).ToList();
                var button = _ui.Button(template.Label, () =>
                {
                    foreach (var (kind, check) in options) check.IsChecked = kinds.Contains(kind);
                    feedback.Text = L("Unavailable types were skipped.", "Pominięto niedostępne typy.");
                    feedback.IsVisible = kinds.Count != template.Permissions.Length;
                }, "accent");
                button.IsEnabled = kinds.Count != 0;
                buttons.Children.Add(button);
            }
            content.Children.Add(_ui.Note(L("Fill from a preset and review below.", "Użyj zestawu i sprawdź zaznaczenie poniżej.")));
            content.Children.Add(buttons);
            content.Children.Add(feedback);
        }
        content.Children.Add(ResponsiveGrid("*,*", 15, 3, 395, options.Values.ToArray()));
        content.Children.Add(EffectWarnings(options));
        return new ScopeForm(content, () =>
        {
            var types = Selected();
            if (types.Length == 0) throw new ServiceException("empty_scope", 422);
            return types;
        });
    }

    private string[] AvailableTypes() => _host.EffectivePermissions
        .Where(_host.Catalog.Interactions.ContainsKey).ToArray();

    private Control NoTypes() => _ui.Card(Stack(14, _ui.Title(L("Choose what this computer can receive", "Wybierz, co może odbierać ten komputer"), 18),
        _ui.Note(L("Allow at least one type first. You can then share access with the people you choose.",
            "Najpierw zezwól na co najmniej jeden typ. Następnie przyznaj dostęp wybranym osobom.")),
        _ui.Button(L("Open permissions", "Otwórz uprawnienia"), () => Navigate("permissions"), "primary")));

    private void GrantEditor(string id, bool group) => Panel(L("Set access", "Ustaw dostęp"), async (device, api, ct) =>
    {
        var available = AvailableTypes();
        if (available.Length == 0) return NoTypes();
        var templates = (await api.PresetsAsync(device, ct)).Presets;
        var section = Stack(14);
        var members = new Dictionary<string, CheckBox>();
        long revision;
        AccessGrant? previous = null;
        if (group)
        {
            var teams = await api.GroupsAsync(device, ct);
            revision = teams.SafetyRevision;
            var team = teams.Groups.FirstOrDefault(g => g.Id == id);
            if (team == null) return _ui.Note(L("Group unavailable.", "Grupa niedostępna."));
            var prior = team.Grants.Where(g => g.Direction == "receive" && g.DeviceId == device.Id).ToArray();
            section.Children.Add(_ui.Title(team.Label));
            section.Children.Add(_ui.Note(L("Choose current members. New members won’t inherit access. Saving replaces all your grants for this group on this computer.",
                "Wybierz obecnych członków. Nowe osoby nie otrzymają dostępu. Zapis zastąpi wszystkie uprawnienia tej grupy na tym komputerze.")));
            foreach (var person in team.Members.Where(m => m.Eligible))
            {
                var check = _ui.Check("@" + person.Handle, prior.Any(g => g.MemberId == person.Id));
                members.Add(person.Id, check);
                section.Children.Add(check);
            }
            if (members.Count == 0)
            {
                section.Children.Add(_ui.Note(L("Invite someone to the group first.", "Najpierw zaproś kogoś do grupy.")));
                return _ui.Card(section);
            }
            if (prior.Length > 0 && prior.All(g => g.Allowed.SequenceEqual(prior[0].Allowed))) previous = prior[0];
        }
        else
        {
            var contacts = await api.ContactsAsync(device, ct);
            revision = contacts.SafetyRevision;
            var contact = contacts.Connections.FirstOrDefault(c => c.Id == id && c.Status == "friends");
            if (contact == null) return _ui.Note(L("Contact unavailable.", "Kontakt niedostępny."));
            section.Children.Add(_ui.Title("@" + contact.Handle));
            previous = contact.Grants.FirstOrDefault(g => g.Direction == "receive" && g.DeviceId == device.Id);
        }
        var editor = ScopeEditor(available, previous?.Allowed ?? [], templates);
        section.Children.Add(editor.View);
        var allowFlows = _ui.Check(L("Allow automatic sequences (Flows)", "Zezwól na automatyczne scenariusze"), previous?.AllowFlows == true);
        if (!group) section.Children.Add(allowFlows);
        var lifetime = Lifetime(false);
        section.Children.Add(lifetime.View);
        section.Children.Add(_ui.Text(L("Saving allows the selected interactions to start automatically on this computer. Replacing a permission stops its active interactions.",
            "Po zapisaniu wybrane interakcje będą się uruchamiać automatycznie na tym komputerze. Zastąpienie uprawnień zatrzyma powiązane interakcje.")));
        section.Children.Add(Commit(device, L("Save access", "Zapisz dostęp"), async service =>
        {
            var scope = editor.Read();
            var seconds = lifetime.Read()!.Value;
            if (group)
            {
                var selected = members.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToArray();
                if (selected.Length == 0) throw new ServiceException("empty_members", 422);
                await service.GrantGroupAsync(device, id, selected, scope, seconds, revision);
            }
            else await service.GrantAsync(device, id, scope, seconds, revision, allowFlows.IsChecked == true);
        }, success: () =>
        {
            if (group) GroupDetails(id);
            else FriendDetails(id);
        }));
        return _ui.Card(section);
    });

    private void PresetEditor() => Panel(L("Permission presets", "Zestawy uprawnień"), async (device, api, ct) =>
    {
        var items = (await api.PresetsAsync(device, ct)).Presets;
        var page = Stack(12, _ui.Note(L("Presets only fill in a selection. Existing permissions stay unchanged.",
            "Zestaw tylko wypełnia formularz. Przyznane uprawnienia pozostają bez zmian.")));
        if (items.Length < 24) page.Children.Add(_ui.Button(L("New preset", "Nowy zestaw"), () => EditPreset(device, null), "primary"));
        foreach (var preset in items)
            page.Children.Add(_ui.Card(Stack(9, _ui.Title(preset.Label, 17), _ui.Note(ScopeSummary(preset.Permissions)),
                Actions(_ui.Button(L("Edit", "Edytuj"), () => EditPreset(device, preset), "accent"),
                    _ui.Button(L("Delete", "Usuń"), () => Confirm(device, L("Delete preset", "Usuń zestaw"),
                        preset.Label, service => service.RemoveAsync(device, AccountItem.Preset, preset.Id)), "stop")))));
        return page;
    });

    private void EditPreset(Enrollment device, Preset? item)
    {
        var name = new TextBox { Text = item?.Label, MaxLength = 60 };
        var editor = ScopeEditor(_host.Catalog.Interactions.Keys, item?.Permissions ?? [], []);
        Panel(L("Permission preset", "Zestaw uprawnień"), _ui.Card(Stack(14, _ui.Field(L("Preset name", "Nazwa zestawu"), name),
            editor.View, _ui.Note(L("Saving this selection gives nobody access.", "Zapisanie tego zestawu nie przyznaje nikomu dostępu.")),
            Commit(device, L("Save preset", "Zapisz zestaw"), service =>
                service.SavePresetAsync(device, item, name.Text?.Trim() ?? "", editor.Read()), success: PresetEditor))));
    }
}
