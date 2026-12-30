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

internal sealed partial class Playground
{
    private Control FilePicker(Image preview, Action<string?> choose, Action<string> error)
    {
        var hint = _ui.Note(L("PNG or JPEG · up to 8 MB and 16 MP", "PNG lub JPEG · do 8 MB i 16 MP"));
        var pick = _ui.Button(L("Choose image", "Wybierz obraz"), () => { }, "accent", "image");
        Bitmap? bitmap = null;
        var zone = Stack(7, preview, pick, hint);
        zone.DetachedFromVisualTree += (_, _) =>
        {
            preview.Source = null;
            bitmap?.Dispose();
            bitmap = null;
            choose(null);
        };
        pick.Click += async (_, _) =>
        {
            pick.IsEnabled = false;
            try
            {
                var value = await LocalImage.Pick(host.Main);
                if (value == null || !zone.IsLoaded) return;
                var next = LocalImage.ToBitmap(value);
                preview.Source = next;
                preview.IsVisible = true;
                bitmap?.Dispose();
                bitmap = next;
                choose(value);
                hint.Text = L("Only the resized pixels are sent.", "Wysyłane są tylko przeskalowane piksele.");
            }
            catch (Exception)
            {
                choose(null);
                preview.Source = null;
                bitmap?.Dispose();
                bitmap = null;
                preview.IsVisible = false;
                error(L("Choose a smaller, still PNG or JPEG.", "Wybierz mniejszy, nieruchomy plik PNG lub JPEG."));
            }
            finally { pick.IsEnabled = true; }
        };
        return zone;
    }

    private Grid Swatches(string key, string[] items, string selected, Action<string> changed)
    {
        var buttons = new List<Button>();
        void Mark()
        {
            for (var i = 0; i < buttons.Count; i++)
            {
                var button = buttons[i];
                var active = selected == items[i];
                button.BorderBrush = active ? _ui.Accent : Brushes.Transparent;
                button.BorderThickness = new Thickness(2);
                if (key == "tone")
                {
                    var color = EffectStyle.Ink(items[i]);
                    button.Background = EffectStyle.Background(items[i], sample: true);
                    button.Content = Row(6, _ui.Text(Option(items[i]), 14, color, FontWeight.SemiBold),
                        active ? _ui.Icon("check", color, 15) : new Border());
                }
                else
                {
                    button.Background = active ? _ui.Tint : _ui.Soft;
                    button.Foreground = active ? _ui.Accent : _ui.Ink;
                }
            }
        }
        foreach (var item in items)
        {
            var button = _ui.Button(Option(item), () =>
            {
                selected = item;
                Mark();
                changed(item);
            });
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(6, 6);
            if (key == "symbol")
            {
                button.Content = EffectStyle.Glyph(item, 26);
                ToolTip.SetTip(button, Option(item));
            }
            if (key == "tone") button.MinHeight = 52;
            buttons.Add(button);
        }
        Mark();
        var columns = key == "tone" ? "*,*" : string.Join(',', buttons.Select(_ => "*"));
        return ResponsiveGrid(columns, 8, 8, key == "tone" ? 280 : 248, buttons.ToArray());
    }

    private Control PositionPicker(Field field, Dictionary<string, Func<object?>> extract)
    {
        string? selected = null;
        var buttons = new Dictionary<string, Button>();
        var caption = _ui.Text("", 13, _ui.Ink, FontWeight.SemiBold);
        Button auto = null!;
        auto = _ui.Button(L("Automatic", "Automatycznie"), () => Mark(null), "flat");
        auto.MinHeight = 28;
        auto.Padding = new Thickness(2, 4);
        void Mark(string? value)
        {
            selected = value;
            caption.Text = value == null ? L("Automatic", "Automatycznie") : Option(value);
            auto.IsVisible = value != null;
            foreach (var (position, button) in buttons)
            {
                var chosen = selected == position;
                button.Background = chosen ? _ui.AccentFill : Brushes.Transparent;
                ((Border)button.Content!).Background = chosen ? Brushes.White : _ui.Muted;
            }
        }
        foreach (var spot in field.Options!)
        {
            var button = _ui.Button(Option(spot), () => Mark(spot), "flat");
            button.Content = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4) };
            button.Width = 40;
            button.MinHeight = button.Height = 27;
            button.CornerRadius = new CornerRadius(6);
            button.Padding = new Thickness(0);
            ToolTip.SetTip(button, Option(spot));
            buttons[spot] = button;
        }
        Mark(null);
        var grid = ResponsiveGrid("Auto,Auto,Auto", 2, 2, 0, buttons.Values.ToArray());
        var border = new Border { Padding = new Thickness(4), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2),
            BorderBrush = _ui.Line, Background = _ui.Soft, Child = grid, HorizontalAlignment = HorizontalAlignment.Left };
        var detail = Stack(3, _ui.Note(field.Label.In(Locale)), caption, auto);
        detail.VerticalAlignment = VerticalAlignment.Center;
        var result = ResponsiveColumns("Auto,*", 14, 274, border, detail);
        extract["position"] = () => result.IsVisible ? selected : null;
        return result;
    }

    private string Option(string option) => option switch
    {
        "chime" or "bell" or "pop" => ApprovedAudio.Title(option, host.Prefs),
        "sky" => L("Sky", "Niebo"), "mint" => L("Mint", "Mięta"), "sunset" => L("Sunset", "Zachód słońca"),
        "glass" => L("Glass", "Szkło"), "solo" => L("Single", "Jedno"), "scatter" => L("Scatter", "Rozsypka"),
        "avalanche" => L("Avalanche", "Lawina"),
        "heart" => L("Heart", "Serce"), "star" => L("Star", "Gwiazda"), "clap" => L("Applause", "Oklaski"),
        "sparkles" => L("Sparkles", "Iskry"),
        "top-left" => L("Top left", "Lewy górny róg"), "top" => L("Top", "Góra"), "top-right" => L("Top right", "Prawy górny róg"),
        "left" => L("Left", "Lewa strona"), "center" => L("Center", "Środek"), "right" => L("Right", "Prawa strona"),
        "bottom-left" => L("Bottom left", "Lewy dolny róg"), "bottom" => L("Bottom", "Dół"),
        "bottom-right" => L("Bottom right", "Prawy dolny róg"), _ => option,
    };
}
