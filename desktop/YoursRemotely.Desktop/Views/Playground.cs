using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using YoursRemotely.Core;
using YoursRemotely.Desktop.Platform;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed record SendTarget(string Name, string[] Allowed, Action<InteractionSpec> Send);

/// <summary>One catalog editor. Playground is local. Only a selected grant provides a sender.</summary>
internal sealed partial class Playground(AppHost host, SendTarget? target = null)
{
    private readonly Design _ui = host.Ui;
    private readonly ContentControl _editor = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly Dictionary<string, Button> _choices = new();
    private readonly ComboBox _picker = new() { IsVisible = false };
    private string _selected = "";
    private string Locale => host.Prefs.Locale;
    private string L(string en, string pl) => host.Prefs.L(en, pl);

    internal static string IconFor(string kind) => kind switch
    {
        "open_tab" => "arrow", "image_overlay" => "image", "keyboard_mess" => "shuffle",
        "typing" => "keyboard", "focus" => "focus", "quiz" => "quiz", "reaction" => "heart",
        "choice" => "choice", "click" => "pointer", "sound" => "sound", "overlay" => "desktop",
        "task" => "check", "countdown" => "clock", _ => "message",
    };

    public Control Build()
    {
        var list = Stack(2);
        var available = host.Catalog.Interactions.Where(pair => target == null || target.Allowed.Contains(pair.Key));
        foreach (var group in available.GroupBy(pair => pair.Value.Category))
        {
            var heading = group.Key switch
            {
                "express" => L("Effects", "Efekty"),
                "play" => L("Challenges", "Wyzwania"),
                _ => L("Time & tasks", "Czas i zadania"),
            };
            var title = _ui.Text(heading, 12, _ui.Muted, FontWeight.SemiBold);
            title.Margin = new Thickness(10, list.Children.Count == 0 ? 2 : 10, 0, 3);
            list.Children.Add(title);
            foreach (var (kind, definition) in group)
            {
                var button = _ui.Button(definition.Title.In(Locale), () => Select(kind), "flat", IconFor(kind));
                button.MinHeight = 32;
                button.Padding = new Thickness(10, 6);
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                button.HorizontalContentAlignment = HorizontalAlignment.Left;
                _choices[kind] = button;
                list.Children.Add(button);
            }
        }
        var kinds = _choices.Keys.ToArray();
        if (kinds.Length == 0) return _ui.Note(L("No supported interactions.", "Brak obsługiwanych interakcji."));
        _picker.ItemsSource = kinds.Select(kind => host.Catalog.Interactions[kind].Title.In(Locale)).ToArray();
        AutomationProperties.SetName(_picker, L("Interaction type", "Typ interakcji"));
        _picker.SelectionChanged += (_, _) =>
        {
            if (_picker.SelectedIndex >= 0 && kinds[_picker.SelectedIndex] != _selected)
                Select(kinds[_picker.SelectedIndex]);
        };
        var menu = _ui.Card(list, 10);
        menu.VerticalAlignment = VerticalAlignment.Top;
        var tools = Stack(12);
        if (target == null) tools.Children.Add(new RunningEffects(host).Build());
        else tools.Children.Add(_ui.Note(L("Send to ", "Wyślij do ") + target.Name));
        tools.Children.Add(_editor);
        var columns = Columns("216,*", 14, menu, tools);
        var body = Stack(12, _picker, columns);
        body.SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < 640;
            if (_picker.IsVisible == narrow) return;
            menu.IsVisible = !narrow;
            _picker.IsVisible = narrow;
            columns.ColumnDefinitions[0].Width = new GridLength(narrow ? 0 : 216);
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
            button.Background = id == kind ? _ui.Tint : Brushes.Transparent;
            var foreground = id == kind ? _ui.Accent : _ui.Ink;
            var label = host.Catalog.Interactions[id].Title.In(Locale);
            button.Content = Row(10, _ui.Icon(IconFor(id), foreground, 16), _ui.Text(label, 13, foreground, FontWeight.SemiBold));
        }

        var module = host.Catalog.Interactions[kind];
        var example = module.Examples[Locale];
        var title = _ui.Title(module.Title.In(Locale), 21);
        var heading = target == null ? Columns("*,Auto", 10, title, _ui.Badge(L("Local", "Lokalnie"))) : (Control)title;
        var controls = Stack(13, Stack(5, heading, _ui.Note(module.Description.In(Locale))));
        var extract = new Dictionary<string, Func<object?>>();
        var error = _ui.Text("", 13, _ui.Danger);
        error.IsVisible = false;
        void Error(string message) { error.Text = message; error.IsVisible = true; }
        Control? position = null;
        var preview = new Image { IsVisible = false, Height = 115, Stretch = Stretch.Uniform };
        foreach (var (key, field) in module.Fields)
        {
            var label = field.Label.In(Locale);
            example.TryGetProperty(key, out var value);
            Control input;
            switch (key)
            {
                case "scope":
                    extract[key] = () => "practice";
                    continue;
                case "position":
                    position = PositionPicker(field, extract);
                    continue;
                case "tone":
                case "symbol":
                case "motion":
                    var selection = field.Optional ? "solo" : value.GetString()!;
                    input = Swatches(key, field.Options!, selection, selected =>
                    {
                        selection = selected;
                        if (key == "motion" && position != null) position.IsVisible = selected == "solo";
                    });
                    extract[key] = () => selection;
                    break;
                case "image":
                    string? encoded = null;
                    input = FilePicker(preview, pixels => encoded = pixels, Error);
                    extract[key] = () => encoded;
                    break;
                case "opacity":
                    var slider = new Slider { Minimum = field.Min, Maximum = field.Max, Value = value.GetInt32(),
                        TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 5 };
                    var opacity = _ui.Text("", 15, _ui.Accent, FontWeight.Bold);
                    AutomationProperties.SetName(slider, label);
                    void Adjust()
                    {
                        preview.Opacity = slider.Value / 100;
                        opacity.Text = $"{slider.Value:0}%";
                    }
                    Adjust();
                    slider.ValueChanged += (_, _) => Adjust();
                    input = Columns("*,Auto", 10, slider, opacity);
                    extract[key] = () => (int)Math.Round(slider.Value);
                    break;
                case "clip":
                    input = Swatches(key, field.Options!, value.GetString()!, name => extract[key] = () => name);
                    extract[key] = () => value.GetString();
                    break;
                default:
                    input = Input(field, key, value, extract);
                    if (field.Type == "list") label += L(" (one per line)", " (każda w osobnym wierszu)");
                    break;
            }
            controls.Children.Add(_ui.Field(label, input));
        }

        var typing = kind == "typing";
        var deadline = _ui.Check(L("Set a deadline", "Ustaw limit czasu"), false);
        var duration = Numeric(module.Duration.Min, module.Duration.Max - (typing ? 1 : 0), typing ? 60 : module.Duration.Default);
        if (module.Duration.Max > module.Duration.Min)
        {
            var time = _ui.Field(L("Duration in seconds", "Czas w sekundach"), duration);
            if (typing)
            {
                var note = _ui.Note(L("Safety stop after 10 minutes.", "Zabezpieczenie po 10 minutach."));
                time.IsVisible = false;
                controls.Children.Add(Stack(3, deadline, note));
                deadline.IsCheckedChanged += (_, _) =>
                {
                    time.IsVisible = deadline.IsChecked == true;
                    note.IsVisible = !time.IsVisible;
                };
            }
            if (position != null && kind is not ("reaction" or "typing"))
            {
                time.VerticalAlignment = VerticalAlignment.Center;
                controls.Children.Add(ResponsiveColumns("1.5*,*", 14, 490, position, time));
            }
            else
            {
                if (position != null) controls.Children.Insert(controls.Children.Count - (typing ? 1 : 0), position);
                controls.Children.Add(time);
            }
        }

        void Submit()
        {
            error.IsVisible = false;
            if (host.Paused && target == null)
            {
                Error(L("Resume interactions to preview.", "Wznów interakcje, aby uruchomić podgląd."));
                return;
            }
            var fields = new Dictionary<string, object>();
            foreach (var (key, read) in extract)
                if (read() is { } val) fields[key] = val;
            if (kind == "image_overlay" && !fields.ContainsKey("image"))
            {
                Error(L("Choose an image first.", "Najpierw wybierz obraz."));
                return;
            }
            var seconds = typing && deadline.IsChecked != true ? module.Duration.Default : Read(duration);
            var spec = new InteractionSpec(kind, JsonSerializer.SerializeToElement(fields), seconds);
            if (!host.Catalog.Validate(spec))
            {
                Error(kind == "open_tab" ? L("Use an HTTPS domain without a login or port.", "Użyj domeny HTTPS bez danych logowania i portu.")
                    : L("Check the fields and use unique options.", "Sprawdź pola i użyj różnych opcji."));
                return;
            }
            if (target != null) target.Send(spec);
            else if (!host.Preview(spec))
                Error(L("Stop a running effect before starting this one.", "Wyłącz działający efekt, zanim uruchomisz kolejny."));
        }

        controls.Children.Add(error);
        controls.Children.Add(ResponsiveColumns("Auto,Auto", 8, 356,
            _ui.Button(target == null ? L("Run preview", "Uruchom podgląd") : L("Send", "Wyślij"), Submit, "primary", "play"),
            _ui.Button(L("Reset example", "Przywróć przykład"), () => Select(kind), "flat")));
        _editor.Content = _ui.Card(controls, 19);
    }

    private Control Input(Field field, string key, JsonElement value, Dictionary<string, Func<object?>> extract)
    {
        switch (field.Type)
        {
            case "number":
                var offset = key == "answer" ? 1 : 0;
                var number = Numeric(field.Min + offset, field.Max + offset, value.GetInt32() + offset);
                extract[key] = () => Read(number) - offset;
                return number;
            case "list":
                var lines = new TextBox { AcceptsReturn = true, MinHeight = 88, MaxLength = 310,
                    Text = string.Join(Environment.NewLine, value.EnumerateArray().Select(e => e.GetString())) };
                extract[key] = () => (lines.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                return lines;
            default:
                var url = field.Type == "url";
                var text = new TextBox { Text = url ? "" : value.GetString(), PlaceholderText = url ? "https://example.org/" : null,
                    MaxLength = field.Max, TextWrapping = TextWrapping.Wrap, MinHeight = field.Max >= 160 && !url ? 76 : 40 };
                extract[key] = () => text.Text?.Trim() ?? "";
                return text;
        }
    }

    private static NumericUpDown Numeric(int min, int max, int value) =>
        new() { Minimum = min, Maximum = max, Increment = 1, Value = value, FormatString = "0", ClipValueToMinMax = true };

    private static int Read(NumericUpDown number) =>
        number.Value is decimal v && v == decimal.Truncate(v) ? (int)v : -1;
}
