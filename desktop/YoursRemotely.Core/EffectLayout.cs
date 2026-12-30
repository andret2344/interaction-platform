namespace YoursRemotely.Core;

/// <summary>Compute placements in display pixels, keeping content dimensions in DIPs.</summary>
public static class EffectLayout
{
    private static readonly string[] Slots =
        ["center", "top-right", "bottom-left", "top-left", "bottom-right", "top", "bottom", "left", "right"];

    public static WindowBounds Place(DisplayArea display, double width, double height, string? position,
        IReadOnlyList<WindowBounds> occupied, WindowBounds? previousTap = null, Random? random = null)
    {
        if (!display.Usable) throw new ArgumentOutOfRangeException(nameof(display));
        var margin = Math.Min(display.Pixels(20), Math.Min(display.Width, display.Height) / 12);
        var safe = display with
        {
            Left = display.Left + margin, Top = display.Top + margin,
            Width = display.Width - 2 * margin, Height = display.Height - 2 * margin,
        };
        WindowBounds Slot(string anchor)
        {
            var x = anchor.EndsWith("left", StringComparison.Ordinal) ? 0 :
                anchor.EndsWith("right", StringComparison.Ordinal) ? 1 : .5;
            var y = anchor.StartsWith("top", StringComparison.Ordinal) ? 0 :
                anchor.StartsWith("bottom", StringComparison.Ordinal) ? 1 : .5;
            return safe.Fit(width, height, 0, 0, x, y);
        }
        double Covered(WindowBounds at, WindowBounds other)
        {
            var left = Math.Max(at.X, other.X);
            var top = Math.Max(at.Y, other.Y);
            var right = Math.Min(at.X + display.Pixels(at.Width), other.X + display.Pixels(other.Width));
            var bottom = Math.Min(at.Y + display.Pixels(at.Height), other.Y + display.Pixels(other.Height));
            return (double)Math.Max(0, right - left) * Math.Max(0, bottom - top);
        }
        double Overlap(WindowBounds at) => occupied.Sum(other => Covered(at, other));

        if (previousTap is not { } last)
            return position == null ? Slots.Select(Slot).MinBy(Overlap) : Slot(position);

        // A second click at the previous location should not count. Keep a fallback for tiny displays.
        random ??= Random.Shared;
        return Enumerable.Range(0, 24)
            .Select(_ => safe.Fit(width, height, 0, 0, random.NextDouble(), random.NextDouble()))
            .Concat(Slots.Select(Slot))
            .OrderBy(at => Covered(at, last) > 0)
            .ThenBy(at => Math.Abs(at.X - last.X) + Math.Abs(at.Y - last.Y) < display.Pixels(180))
            .ThenBy(Overlap).First();
    }
}
