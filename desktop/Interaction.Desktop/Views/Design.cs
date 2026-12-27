using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Interaction.Desktop.Platform;
using Path = Avalonia.Controls.Shapes.Path;

namespace Interaction.Desktop.Views;

internal sealed class Design(Preferences prefs)
{
    public string L(string en, string pl) => prefs.L(en, pl);
    public IBrush Background => Brush(prefs.Dark ? "#111522" : "#f5f6fb");
    public IBrush Surface => Brush(prefs.Dark ? "#1c2132" : "#ffffff");
    public IBrush Ink => Brush(prefs.Dark ? "#f5f6ff" : "#1d2439");
    public IBrush Muted => Brush(prefs.Dark ? "#b1bad0" : "#5c657b");
    public IBrush Line => Brush(prefs.Dark ? "#343b50" : "#e2e5ef");
    public IBrush Soft => Brush(prefs.Dark ? "#282f44" : "#eef0f6");
    public IBrush Danger => Brush(prefs.Dark ? "#ff9aa7" : "#b1243e");
    public IBrush DangerSoft => Brush(prefs.Dark ? "#492635" : "#ffedf0");
    public IBrush Success => Brush(prefs.Dark ? "#6fe6c0" : "#087454");
    public IBrush Accent => Brush(prefs.Accent switch
    {
        "ocean" => prefs.Dark ? "#82ccff" : "#0969af",
        "forest" => prefs.Dark ? "#79e3bc" : "#087559",
        _ => prefs.Dark ? "#b6a7ff" : "#5d48d4"
    });
    public IBrush AccentFill => Brush(prefs.Accent switch
    {
        "ocean" => "#0969af", "forest" => "#087559", _ => "#604bdb"
    });
    public IBrush Tint => Brush(prefs.Accent switch
    {
        "ocean" => prefs.Dark ? "#193956" : "#e4f2ff",
        "forest" => prefs.Dark ? "#1a3e34" : "#e0f6ef",
        _ => prefs.Dark ? "#302958" : "#eeebff"
    });

    public static SolidColorBrush Brush(string color) => new(Color.Parse(color));

    public TextBlock Text(string text, double size = 14, IBrush? color = null, FontWeight? weight = null) => new()
    {
        Text = text, FontSize = size, FontWeight = weight ?? FontWeight.Normal, Foreground = color ?? Ink,
        TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
    };

    public TextBlock Title(string text, double size = 22) => Text(text, size, Ink, FontWeight.Bold);
    public TextBlock Note(string text) => Text(text, 13, Muted);

    public static StackPanel Stack(double spacing, params Control[] children)
    {
        var result = new StackPanel { Spacing = spacing };
        foreach (var item in children) result.Children.Add(item);
        return result;
    }

    public static StackPanel Row(double spacing, params Control[] children)
    {
        var result = Stack(spacing, children);
        result.Orientation = Orientation.Horizontal;
        result.VerticalAlignment = VerticalAlignment.Center;
        return result;
    }

    public static Grid Columns(string widths, double gap, params Control[] children)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(widths), ColumnSpacing = gap };
        for (var i = 0; i < children.Length; i++)
        {
            Grid.SetColumn(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    // Reflow existing controls in place so a resize never discards form values or focus.
    public static Grid ResponsiveColumns(string widths, double gap, double breakpoint, params Control[] children)
        => ResponsiveGrid(widths, gap, gap, breakpoint, children);

    public static Grid ResponsiveGrid(string widths, double gap, double rowGap, double breakpoint, params Control[] children)
    {
        var grid = new Grid { ColumnSpacing = gap, RowSpacing = rowGap };
        foreach (var child in children) grid.Children.Add(child);
        void Arrange(bool narrow)
        {
            grid.ColumnDefinitions = new ColumnDefinitions(narrow ? "*" : widths);
            int columns = grid.ColumnDefinitions.Count;
            grid.RowDefinitions = new RowDefinitions();
            for (int i = 0; i < children.Length; i++)
            {
                if (i % columns == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Grid.SetRow(children[i], i / columns);
                Grid.SetColumn(children[i], i % columns);
            }
        }
        bool stacked = false;
        Arrange(stacked);
        grid.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < breakpoint;
            if (narrow == stacked) return;
            stacked = narrow;
            Arrange(stacked);
        };
        return grid;
    }

    public static void FitWindow(Window window, double width, double height)
    {
        var screens = window.Screens;
        var screen = (window.IsVisible ? screens.ScreenFromWindow(window) : null) ??
            screens.Primary ?? screens.All.FirstOrDefault();
        if (screen != null)
        {
            // WorkingArea is in physical pixels and excludes the shell taskbar. Allow room for window decorations.
            var bounds = screen.WorkingArea;
            width = Math.Min(width, bounds.Width / screen.Scaling - 24);
            height = Math.Min(height, bounds.Height / screen.Scaling - 56);
        }
        window.Width = Math.Max(width, window.MinWidth);
        window.Height = Math.Max(height, window.MinHeight);
    }

    // The display used before hiding in the tray may no longer be attached.
    public static void RestoreBounds(Window window)
    {
        if (!window.IsVisible || window.WindowState != WindowState.Normal) return;
        FitWindow(window, window.Width, window.Height);
        var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
        if (screen == null) return;
        var area = screen.WorkingArea;
        int Scale(double value) => (int)Math.Ceiling(value * screen.Scaling);
        var size = window.FrameSize ?? new Size(window.Width + 12, window.Height + 48);
        var right = Math.Max(area.X, area.Right - Scale(size.Width));
        var bottom = Math.Max(area.Y, area.Bottom - Scale(size.Height));
        var current = window.Position;
        var visible = new PixelPoint(Math.Clamp(current.X, area.X, right), Math.Clamp(current.Y, area.Y, bottom));
        if (visible != current) window.Position = visible;
    }

    public static Grid Rows(string heights, double gap, params Control[] children)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions(heights), RowSpacing = gap };
        for (var i = 0; i < children.Length; i++)
        {
            Grid.SetRow(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    public Border Card(Control child, double padding = 22, IBrush? fill = null) => new()
    {
        Background = fill ?? Surface, BorderBrush = fill ?? Line, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(15), Padding = new Thickness(padding), Child = child,
    };

    public Border Badge(string text, IBrush? ink = null, IBrush? fill = null) => new()
    {
        Background = fill ?? Tint, Padding = new Thickness(11, 6), CornerRadius = new CornerRadius(20),
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
        Child = Text(text, 12, ink ?? Accent, FontWeight.SemiBold),
    };

    public Button Button(string text, Action onClick, string variant = "soft", string? glyph = null)
    {
        var (background, foreground) = variant switch
        {
            "primary" => (AccentFill, (IBrush)Brushes.White),
            "stop" => (DangerSoft, Danger),
            "danger" => (Brush("#ba2842"), (IBrush)Brushes.White),
            "flat" => (Brushes.Transparent, Muted),
            "accent" => (Tint, Accent),
            _ => (Soft, Ink),
        };
        var button = new Button
        {
            Content = glyph == null ? text : Row(9, Icon(glyph, foreground, 17), Text(text, 13, foreground, FontWeight.SemiBold)),
            Background = background, Foreground = foreground, VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => onClick();
        return button;
    }

    public StackPanel Field(string title, Control input)
    {
        AutomationProperties.SetName(input, title);
        return Stack(5, Text(title, 13, Ink, FontWeight.SemiBold), input);
    }

    public CheckBox Check(string label, bool value)
    {
        var checkbox = new CheckBox { Content = label, IsChecked = value, Foreground = Ink };
        AutomationProperties.SetName(checkbox, label);
        return checkbox;
    }

    public static Image Logo(double size)
    {
        using var stream = AssetLoader.Open(Brand.Asset("app.png"));
        return new Image { Width = size, Height = size, Source = new Bitmap(stream), VerticalAlignment = VerticalAlignment.Center };
    }

    public Path Icon(string key, IBrush? color = null, double size = 20)
    {
        var path = key switch
        {
            "people" => "M9 3 A4 4 0 1 1 8.99 3 M2 21 V19 Q2 14 9 14 Q16 14 16 19 V21 M16 4 Q22 7 16 11 M18 14 Q22 15 22 21",
            "home" => "M3 10 L12 3 21 10 V21 H15 V14 H9 V21 H3 Z",
            "play" => "M12 2 A10 10 0 1 1 11.99 2 M10 8 L16 12 10 16 Z",
            "shield" => "M12 2 L21 6 V11 Q21 18 12 22 Q3 18 3 11 V6 Z M8 12 L11 15 16 9",
            "permissions" => "M3 6 H8 M13 6 H21 M3 18 H13 M18 18 H21 M8 6 A2.5 2.5 0 1 0 13 6 A2.5 2.5 0 1 0 8 6 M13 18 A2.5 2.5 0 1 0 18 18 A2.5 2.5 0 1 0 13 18",
            "settings" => "M10 2 H14 L15 5 18 6 21 6 23 10 20 12 21 15 22 17 18 21 15 20 12 22 9 20 6 21 2 17 4 14 4 11 1 9 3 5 7 6 9 4 Z M8 12 A4 4 0 1 0 16 12 A4 4 0 1 0 8 12",
            "link" => "M9 15 L15 9 M7 12 L5 14 A4 4 0 1 0 11 20 L14 17 M17 12 L20 9 A4 4 0 1 0 14 3 L11 6",
            "stop" => "M8 2 H16 L22 8 V16 L16 22 H8 L2 16 V8 Z M12 7 V13 M12 16 V17",
            "pause" => "M8 4 V20 M16 4 V20",
            "desktop" => "M2 4 H22 V17 H2 Z M12 17 V21 M8 21 H16",
            "arrow" => "M5 19 L19 5 M6 5 H19 V18",
            "check" => "M4 13 L10 19 21 5",
            "clock" => "M12 2 A10 10 0 1 1 11.99 2 M12 6 V12 L16 14",
            "message" => "M4 3 H20 Q22 3 22 5 V16 Q22 18 20 18 H9 L3 22 V5 Q3 3 4 3 Z M7 9 H17 M7 13 H13",
            _ => "M12 3 V21 M3 12 H21",
        };
        return new Path
        {
            Data = StreamGeometry.Parse(path), Stroke = color ?? Accent, StrokeThickness = 1.8,
            StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
            Width = size, Height = size, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center,
        };
    }
}
