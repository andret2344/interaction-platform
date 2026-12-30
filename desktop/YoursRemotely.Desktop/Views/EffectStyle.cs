using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace YoursRemotely.Desktop.Views;

internal static class EffectStyle
{
    public static string Emoji(string symbol) => symbol switch
    {
        "heart" => "❤️", "star" => "⭐", "clap" => "👏", "sparkles" => "✨",
        _ => throw new ArgumentOutOfRangeException(nameof(symbol)),
    };

    public static TextBlock Glyph(string symbol, double size) => GlyphFromText(Emoji(symbol), size);

    public static TextBlock GlyphFromText(string glyph, double size) => new()
    {
        Text = glyph, FontSize = size, Foreground = Design.Brush("#ff6b73"),
        FontFamily = new FontFamily(OperatingSystem.IsWindows() ? "Segoe UI Emoji" : "Noto Color Emoji, DejaVu Sans"),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        TextAlignment = TextAlignment.Center,
    };

    public static IBrush Ink(string style) => style == "glass" ? Brushes.White : Design.Brush("#17243a");

    public static IBrush Background(string style, bool sample = false)
    {
        var (start, end) = style switch
        {
            "sky" => ("#a8d7ff", "#daeaff"),
            "mint" => ("#96ecd6", "#dcffc8"),
            "sunset" => ("#ffc483", "#ffacc1"),
            "glass" when sample => ("#252534", "#474856"),
            _ => ("#b0121218", "#99101016"),
        };
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, .2, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, .8, RelativeUnit.Relative),
            GradientStops = [new GradientStop(Color.Parse(start), 0), new GradientStop(Color.Parse(end), 1)],
        };
    }
}
