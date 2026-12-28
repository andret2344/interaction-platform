using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using YoursRemotely.Core;
using YoursRemotely.Desktop.Platform;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed record SendTarget(string Name, string[] Allowed, Action<InteractionSpec> Send);

/// <summary>One catalog editor. Playground is always local. Only a selected grant provides a sender.</summary>
internal sealed class Playground(AppHost host, SendTarget? target = null)
{
    private readonly Design _ui = host.Ui;
    private readonly ContentControl _editor = new();
    private readonly Dictionary<string, Button> _choices = new();
    private readonly ComboBox _picker = new() { IsVisible = false };
    private string _selected = "";
    private string Locale => host.Prefs.Locale;
    private string L(string en, string pl) => host.Prefs.L(en, pl);

    public Control Build()
    {
        var list = Stack(4);
        foreach (var (kind, definition) in host.Catalog.Interactions)
        {
            if (target != null && !target.Allowed.Contains(kind)) continue;
            var button = _ui.Button(definition.Title.In(Locale), () => Select(kind), "flat");
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            _choices[kind] = button;
            list.Children.Add(button);
        }
        string[] kinds = _choices.Keys.ToArray();
        if (kinds.Length == 0) return _ui.Note(L("No supported interactions.", "Brak obsługiwanych interakcji."));
        _picker.ItemsSource = kinds.Select(kind => host.Catalog.Interactions[kind].Title.In(Locale)).ToArray();
        AutomationProperties.SetName(_picker, L("Interaction type", "Typ interakcji"));
        _picker.SelectionChanged += (_, _) =>
        {
            if (_picker.SelectedIndex >= 0 && kinds[_picker.SelectedIndex] != _selected)
                Select(kinds[_picker.SelectedIndex]);
        };
        var menu = _ui.Card(list, 10);
        var columns = Columns("205,*", 14, menu, _editor);
        var body = Stack(13, _ui.Note(target != null ? L("Send to ", "Wyślij do ") + target.Name : L("Private practice. Nothing here is sent to another person.",
                "Prywatne próby. Niczego nie wysyłamy innym osobom.")), _picker, columns);
        body.SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < 640;
            if (_picker.IsVisible == narrow) return;
            menu.IsVisible = !narrow;
            _picker.IsVisible = narrow;
            columns.ColumnDefinitions[0].Width = new GridLength(narrow ? 0 : 205);
            columns.ColumnSpacing = narrow ? 0 : 14;
        };
        Select(kinds[0]);
        return body;
    }

    private void Select(string kind)
    {
        _selected = kind;
        _picker.SelectedIndex = _choices.Keys.ToList().IndexOf(kind);
        foreach (var (id, button) in _choices)
        {
            button.Background = id == kind ? _ui.Tint : _ui.Surface;
            button.Foreground = id == kind ? _ui.Accent : _ui.Ink;
        }
        var module = host.Catalog.Interactions[kind];
        var example = module.Examples[Locale];
        var controls = Stack(13, _ui.Title(module.Title.In(Locale)), _ui.Note(module.Description.In(Locale)));
        var extract = new Dictionary<string, Func<object>>();
        foreach (var (key, field) in module.Fields)
        {
            var label = field.Label.In(Locale);
            var value = example.GetProperty(key);
            Control input;
            switch (field.Type)
            {
                case "number":
                    var offset = key == "answer" ? 1 : 0;
                    var number = Numeric(field.Min + offset, field.Max + offset, value.GetInt32() + offset);
                    input = number;
                    extract[key] = () => Read(number) - offset;
                    break;
                case "list":
                    label += L(" (one per line)", " (każda w osobnym wierszu)");
                    var lines = new TextBox { AcceptsReturn = true, MinHeight = 88, MaxLength = 310,
                        Text = string.Join(Environment.NewLine, value.EnumerateArray().Select(e => e.GetString())) };
                    input = lines;
                    extract[key] = () => (lines.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    break;
                case "pool":
                    var pool = new Dictionary<string, CheckBox>();
                    var options = Stack(3);
                    foreach (var name in field.Options!)
                    {
                        if (target != null && !target.Allowed.Contains(name)) continue;
                        pool[name] = _ui.Check(host.Catalog.Interactions[name].Title.In(Locale),
                            value.EnumerateArray().Any(v => v.GetString() == name));
                        options.Children.Add(pool[name]);
                    }
                    input = options;
                    extract[key] = () => pool.Where(e => e.Value.IsChecked == true).Select(e => e.Key).ToArray();
                    break;
                case "select" when key == "clip":
                    // Keep the small, approved sound library visible before playback.
                    var clips = field.Options!.Select(name => new RadioButton
                    {
                        Content = Option(name), GroupName = "ApprovedSound",
                        IsChecked = name == value.GetString(), Foreground = _ui.Ink,
                        HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 38,
                    }).ToArray();
                    input = ResponsiveColumns(string.Join(',', clips.Select(_ => "*")), 8, 336, clips);
                    extract[key] = () =>
                    {
                        var selected = Array.FindIndex(clips, item => item.IsChecked == true);
                        return selected < 0 ? "" : field.Options![selected];
                    };
                    break;
                case "select":
                    var select = new ComboBox
                    {
                        ItemsSource = field.Options!.Select(Option).ToArray(),
                        SelectedIndex = Array.IndexOf(field.Options!, value.GetString()),
                    };
                    input = select;
                    extract[key] = () => field.Options![select.SelectedIndex];
                    break;
                default:
                    var text = new TextBox { Text = value.GetString(), MaxLength = field.Max, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
                    input = text;
                    extract[key] = () => text.Text?.Trim() ?? "";
                    break;
            }
            controls.Children.Add(_ui.Field(label, input));
        }
        var duration = Numeric(module.Duration.Min, module.Duration.Max, module.Duration.Default);
        if (module.Duration.Max > module.Duration.Min)
            controls.Children.Add(_ui.Field(L("Duration in seconds", "Czas w sekundach"), duration));
        var error = _ui.Text("", 13, _ui.Danger);
        error.IsVisible = false;
        controls.Children.Add(error);
        controls.Children.Add(ResponsiveColumns("Auto,Auto", 8, 356,
            _ui.Button(target == null ? L("Run preview", "Uruchom podgląd") : L("Send", "Wyślij"), () =>
            {
                var config = JsonSerializer.SerializeToElement(extract.ToDictionary(e => e.Key, e => e.Value()));
                var spec = new InteractionSpec(kind, config, Read(duration));
                error.IsVisible = false;
                if ((host.Paused && target == null) || !host.Catalog.Validate(spec))
                {
                    error.IsVisible = true;
                    error.Text = host.Paused && target == null ? L("Resume interactions to preview.", "Wznów interakcje, aby uruchomić podgląd.")
                        : L("Check the fields and use unique options.", "Sprawdź pola i użyj różnych opcji.");
                    return;
                }
                if (target == null) host.Preview(spec);
                else target.Send(spec);
            }, "primary", "play"),
            _ui.Button(L("Reset example", "Przywróć przykład"), () => Select(kind))));
        if (target == null) controls.Children.Add(_ui.Note(L("Use Dismiss or Escape to cancel at any time.", "Anuluj w dowolnej chwili przyciskiem Zamknij lub Escape.")));
        var card = _ui.Card(controls);
        card.VerticalAlignment = VerticalAlignment.Top;
        _editor.Content = card;
    }

    private static NumericUpDown Numeric(int min, int max, int value) =>
        new() { Minimum = min, Maximum = max, Increment = 1, Value = value, FormatString = "0", ClipValueToMinMax = true };

    private static int Read(NumericUpDown number) =>
        number.Value is decimal v && v == decimal.Truncate(v) ? (int)v : -1;

    private string Option(string option) => option switch
    {
        "chime" or "bell" or "pop" => ApprovedAudio.Title(option, host.Prefs),
        "sky" => L("Sky", "Niebo"), "mint" => L("Mint", "Mięta"), "sunset" => L("Sunset", "Zachód słońca"),
        "heart" => L("Heart", "Serce"), "star" => L("Star", "Gwiazda"), "clap" => L("Applause", "Oklaski"),
        "sparkles" => L("Sparkles", "Iskry"), _ => option
    };
}
