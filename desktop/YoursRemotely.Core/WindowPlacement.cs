namespace YoursRemotely.Core;

/// <summary>Monitor coordinates are physical pixels. Width and height of a window are device-independent.</summary>
public readonly record struct DisplayArea(string Name, int Left, int Top, int Width, int Height, double Scale, bool Primary)
{
    public bool Usable => Width > 0 && Height > 0 && Scale is >= 0.5 and <= 16;
    public int Pixels(double units) => (int)Math.Ceiling(units * Scale);

    public static DisplayArea? Select(IEnumerable<DisplayArea> displays, WindowPlacement? previous)
    {
        var usable = displays.Where(a => a.Usable).ToArray();
        if (usable.Length == 0) return null;
        if (previous is { Valid: true })
        {
            var known = usable.Where(a => a.Name == previous.Monitor).ToArray();
            foreach (var area in known)
                if (area.Left == previous.MonitorX && area.Top == previous.MonitorY) return area;
            if (previous.Monitor.Length > 0 && known.Length == 1) return known[0];
        }
        foreach (var area in usable) if (area.Primary) return area;
        return usable[0];
    }

    public WindowBounds Fit(double width, double height, double frameWidth, double frameHeight,
        double offsetX = 0.5, double offsetY = 0.5)
    {
        if (!Usable) throw new ArgumentOutOfRangeException(nameof(Scale));
        // Reserve the frame first and round client dimensions down so fractional scaling cannot clip an edge.
        var w = Math.Clamp(width, 1, Math.Max(1, Math.Floor(Width / Scale - frameWidth)));
        var h = Math.Clamp(height, 1, Math.Max(1, Math.Floor(Height / Scale - frameHeight)));
        var freeX = Math.Max(0, Width - Pixels(w + frameWidth));
        var freeY = Math.Max(0, Height - Pixels(h + frameHeight));
        var x = Left + (int)Math.Round(freeX * Math.Clamp(offsetX, 0, 1));
        var y = Top + (int)Math.Round(freeY * Math.Clamp(offsetY, 0, 1));
        return new WindowBounds(x, y, w, h);
    }

    public WindowPlacement Remember(int x, int y, double width, double height, double frameWidth, double frameHeight)
    {
        static double Fraction(int distance, int remaining) =>
            remaining <= 0 ? 0.5 : Math.Clamp((double)distance / remaining, 0, 1);
        return new WindowPlacement(Name, Left, Top, width, height,
            Fraction(x - Left, Width - Pixels(width + frameWidth)),
            Fraction(y - Top, Height - Pixels(height + frameHeight)));
    }
}

public readonly record struct WindowBounds(int X, int Y, double Width, double Height);

public sealed record WindowPlacement(string Monitor, int MonitorX, int MonitorY, double Width, double Height,
    double OffsetX, double OffsetY, bool Maximized = false)
{
    public bool Valid => Monitor is { Length: <= 256 } && Width is >= 100 and <= 32768 && Height is >= 100 and <= 32768 &&
        OffsetX is >= 0 and <= 1 && OffsetY is >= 0 and <= 1;

    public WindowBounds Restore(DisplayArea area, double frameWidth, double frameHeight)
    {
        var sameDisplay = Valid && Monitor == area.Name && (Monitor.Length > 0 || MonitorX == area.Left && MonitorY == area.Top);
        return area.Fit(Valid ? Width : 1080, Valid ? Height : 732, frameWidth, frameHeight,
            sameDisplay ? OffsetX : 0.5, sameDisplay ? OffsetY : 0.5);
    }
}
