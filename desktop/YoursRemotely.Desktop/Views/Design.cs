using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using YoursRemotely.Desktop.Platform;
using YoursRemotely.Core;
using Path = Avalonia.Controls.Shapes.Path;

namespace YoursRemotely.Desktop.Views;

internal sealed class Design(Preferences prefs)
{
    public string L(string en, string pl) => prefs.L(en, pl);
    // A single set of live brushes updates every existing window without replacing controls or timers.
    public SolidColorBrush Background { get; } = new();
    public SolidColorBrush Surface { get; } = new();
    public SolidColorBrush Ink { get; } = new();
    public SolidColorBrush Muted { get; } = new();
    public SolidColorBrush Line { get; } = new();
    public SolidColorBrush Soft { get; } = new();
    public SolidColorBrush Danger { get; } = new();
    public SolidColorBrush DangerSoft { get; } = new();
    public SolidColorBrush Success { get; } = new();
    public SolidColorBrush Accent { get; } = new();
    public SolidColorBrush AccentFill { get; } = new();
    public SolidColorBrush Tint { get; } = new();

    public void ApplyTheme(bool dark)
    {
        Color Choose(string light, string night) => Color.Parse(dark ? night : light);
        Background.Color = Choose("#f5f6fb", "#111522");
        Surface.Color = Choose("#ffffff", "#1c2132");
        Ink.Color = Choose("#1d2439", "#f5f6ff");
        Muted.Color = Choose("#5c657b", "#b1bad0");
        Line.Color = Choose("#e2e5ef", "#343b50");
        Soft.Color = Choose("#eef0f6", "#282f44");
        Danger.Color = Choose("#b1243e", "#ff9aa7");
        DangerSoft.Color = Choose("#ffedf0", "#492635");
        Success.Color = Choose("#087454", "#6fe6c0");
        (Accent.Color, AccentFill.Color, Tint.Color) = prefs.Accent switch
        {
            "ocean" => (Choose("#0969af", "#82ccff"), Color.Parse("#0969af"), Choose("#e4f2ff", "#193956")),
            "forest" => (Choose("#087559", "#79e3bc"), Color.Parse("#087559"), Choose("#e0f6ef", "#1a3e34")),
            _ => (Choose("#5d48d4", "#b6a7ff"), Color.Parse("#604bdb"), Choose("#eeebff", "#302958")),
        };
    }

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

    public static DisplayArea Area(Screen screen)
    {
        var bounds = screen.WorkingArea;
        return new DisplayArea(screen.DisplayName ?? "", bounds.X, bounds.Y,
            bounds.Width, bounds.Height, screen.Scaling, screen.IsPrimary);
    }

    private static Size Decoration(Window window)
    {
        if (window.FrameSize is { } frame && window.ClientSize is { Width: > 0, Height: > 0 } client)
            return new Size(Math.Max(0, frame.Width - client.Width), Math.Max(0, frame.Height - client.Height));
        // Estimate system chrome before the first map. Measured frame dimensions replace it after layout.
        return new Size(16, 48);
    }

    private static void FitSize(Window window, WindowBounds bounds)
    {
        var main = window is ShellWindow;
        window.MinWidth = Math.Min(main ? 510 : 390, bounds.Width);
        window.MinHeight = Math.Min(main ? 280 : 260, bounds.Height);
        window.Width = Math.Max(window.MinWidth, bounds.Width);
        window.Height = Math.Max(window.MinHeight, bounds.Height);
    }

    public static void FitWindow(Window window, double width, double height, Screen? preferred = null)
    {
        var screens = window.Screens;
        var screen = preferred ?? (window.IsVisible ? screens.ScreenFromWindow(window) : null) ??
            screens.Primary ?? screens.All.FirstOrDefault();
        var frame = Decoration(window);
        if (screen != null && Area(screen) is { Usable: true } area)
            FitSize(window, area.Fit(width, height, frame.Width, frame.Height));
        else FitSize(window, new WindowBounds(0, 0, width, height));
    }

    public static WindowPlacement? Placement(Window window)
    {
        if (!window.IsVisible || window.WindowState != WindowState.Normal ||
            window.Screens.ScreenFromWindow(window) is not { } screen || !Area(screen).Usable ||
            window.ClientSize is not { Width: > 0, Height: > 0 } size) return null;
        var frame = Decoration(window);
        var position = window.Position;
        var saved = Area(screen).Remember(position.X, position.Y, size.Width, size.Height, frame.Width, frame.Height);
        return saved.Valid ? saved : null;
    }

    public static void Place(Window window, WindowPlacement saved)
    {
        if (DisplayArea.Select(window.Screens.All.Select(Area), saved) is not { } area) return;
        var frame = Decoration(window);
        var bounds = saved.Restore(area, frame.Width, frame.Height);
        FitSize(window, bounds);
        window.Position = new PixelPoint(bounds.X, bounds.Y);
    }

    // Re-evaluate the *current* display after the move. Never clamp a window to the previous display.
    public static void RestoreBounds(Window window)
    {
        if (!window.IsVisible || window.WindowState != WindowState.Normal) return;
        var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary ?? window.Screens.All.FirstOrDefault();
        if (screen == null || Area(screen) is not { Usable: true } area) return;
        var frame = Decoration(window);
        var current = window.Position;
        var bounds = area.Fit(window.Width, window.Height, frame.Width, frame.Height);
        FitSize(window, bounds);
        var maxX = area.Left + Math.Max(0, area.Width - area.Pixels(bounds.Width + frame.Width));
        var maxY = area.Top + Math.Max(0, area.Height - area.Pixels(bounds.Height + frame.Height));
        var visible = new PixelPoint(Math.Clamp(current.X, area.Left, maxX), Math.Clamp(current.Y, area.Top, maxY));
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
        (IBrush background, IBrush foreground) = variant switch
        {
            "primary" => ((IBrush)AccentFill, (IBrush)Brushes.White),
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
        if (input is NumericUpDown)
        {
            // Paint above both template parts so the editor's focus background cannot clip the ring.
            input = new Grid
            {
                Classes = { "spinner" },
                Children =
                {
                    input,
                    new Border { Classes = { "ring" }, IsHitTestVisible = false, CornerRadius = new CornerRadius(8),
                        BorderBrush = Accent, BorderThickness = new Thickness(2) },
                },
            };
        }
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
            "heart" => "M12 21 L3 12 C-2 4 7 0 12 6 C17 0 26 4 21 12 Z",
            "image" => "M3 3 H21 V21 H3 Z M3 17 L9 11 L13 15 L16 12 L21 17 M15 7 A1 1 0 1 0 17 7 A1 1 0 1 0 15 7",
            "keyboard" => "M2 5 H22 V19 H2 Z M6 9 H7 M11 9 H12 M16 9 H17 M6 12 H7 M11 12 H12 M16 12 H17 M8 15 H16",
            "sound" => "M3 9 H7 L12 5 V19 L7 15 H3 Z M16 9 Q19 12 16 15 M19 6 Q25 12 19 18",
            "shuffle" => "M3 6 H6 Q9 6 12 12 Q15 18 18 18 H21 M18 15 L21 18 L18 21 M3 18 H6 Q8 18 9 16 M15 8 Q16 6 18 6 H21 M18 3 L21 6 L18 9",
            "pointer" => "M4 3 L20 11 L13 13 L11 20 Z M15 15 L21 21",
            "quiz" => "M12 2 A10 10 0 1 1 11.99 2 M9 9 Q9 5 13 6 Q18 8 13 12 Q12 13 12 14 M12 17 V17.2",
            "choice" => "M3 5 L5 7 L8 3 M11 6 H21 M3 12 H6 M11 12 H21 M3 18 H6 M11 18 H21",
            "focus" => "M3 9 V3 H9 M15 3 H21 V9 M21 15 V21 H15 M9 21 H3 V15 M12 8 A4 4 0 1 0 12.01 8",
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
