using YoursRemotely.Core;
using Xunit;

namespace YoursRemotely.Tests;

public sealed class DisplayTests
{
    private static readonly DisplayArea Main = new("A", 0, 40, 1920, 1040, 1, true);

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    public void EveryWindowAndFrameStaysInsidePhysicalWorkArea(double scale)
    {
        foreach (var target in new[]
        {
            Main with { Scale = scale },
            new DisplayArea("B", -1366, -400, 1366, 728, scale, false),
            new DisplayArea("C", 1919, 87, 1001, 583, scale, false),
        })
        foreach (var (w, h) in new[] { (1080,732), (580,276), (490,540), (490,395), (490,365), (616,364) })
        foreach (var margin in new[] { (16,48), (9,35), (0,0) })
        foreach (double offset in new[] { -1d, 0, 0.25, 0.5, 1, 2 })
        {
            var b = target.Fit(w, h, margin.Item1, margin.Item2, offset, 1 - offset);
            Assert.InRange(b.Width, 1, w);
            Assert.InRange(b.Height, 1, h);
            Assert.InRange(b.X, target.Left, target.Left + target.Width - target.Pixels(b.Width + margin.Item1));
            Assert.InRange(b.Y, target.Top, target.Top + target.Height - target.Pixels(b.Height + margin.Item2));
            var remembered = target.Remember(b.X, b.Y, b.Width, b.Height, margin.Item1, margin.Item2);
            Assert.Equal(b, remembered.Restore(target, margin.Item1, margin.Item2));
        }
    }

    [Fact]
    public void RestorePrefersTheSameMonitorAfterMovingItOrChangingDpi()
    {
        var old = new DisplayArea("B", -1920, -107, 1920, 1040, 1, false);
        var saved = old.Remember(-1610, 90, 810, 475, 16, 48);
        var moved = old with { Left = 1920, Top = 0, Scale = 1.75 };
        Assert.Equal(moved, DisplayArea.Select([Main, moved], saved));
        var b = saved.Restore(moved, 16, 48);
        Assert.Equal(810, b.Width);
        Assert.Equal(475, b.Height);
        Assert.InRange(b.X, moved.Left, moved.Left + moved.Width - moved.Pixels(826));
        Assert.InRange(b.Y, 0, moved.Height - moved.Pixels(523));
    }

    [Fact]
    public void DisconnectedOrInvalidMonitorFallsBackToCurrentWorkArea()
    {
        var saved = new WindowPlacement("B", 3000, 0, 1320, 870, 1, 1);
        Assert.Equal(Main, DisplayArea.Select([Main], saved));
        Assert.Equal(Main.Fit(1320, 870, 16, 48), saved.Restore(Main, 16, 48));
        var bad = saved with { OffsetX = double.NaN, Height = -4 };
        Assert.False(bad.Valid);
        Assert.Equal(Main.Fit(1080, 732, 16, 48), bad.Restore(Main, 16, 48));
        Assert.Null(DisplayArea.Select([Main with { Scale = 0 }], saved));
    }
}
