using YoursRemotely.Core;
using Xunit;

namespace YoursRemotely.Tests;

public sealed class EffectLayoutTests
{
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    public void SlotsAndMovingTapsStayOnTheSelectedDisplay(double scale)
    {
        var monitor = new DisplayArea("left", -1931, -216, 1913, 1047, scale, false);
        var anchors = Catalog.Load().Interactions["overlay"].Fields["position"].Options!;
        void Contained(WindowBounds at)
        {
            Assert.InRange(at.X, monitor.Left, monitor.Left + monitor.Width - monitor.Pixels(at.Width));
            Assert.InRange(at.Y, monitor.Top, monitor.Top + monitor.Height - monitor.Pixels(at.Height));
        }
        var placements = anchors.Select(a => EffectLayout.Place(monitor, 240, 138, a, [])).ToArray();
        Assert.Equal(9, placements.Distinct().Count());
        Assert.All(placements, Contained);
        Assert.True(placements[0].X < placements[4].X && placements[4].X < placements[8].X);
        Assert.True(placements[0].Y < placements[4].Y && placements[4].Y < placements[8].Y);
        Assert.Equal(placements[4], EffectLayout.Place(monitor, 240, 138, null, []));
        Assert.NotEqual(placements[4], EffectLayout.Place(monitor, 240, 138, null, [placements[4]]));
        Assert.Equal(placements[4], EffectLayout.Place(monitor, 240, 138, "center", [placements[4]]));
        Contained(EffectLayout.Place(monitor, 4000, 1500, "bottom-right", []));
        var tap = EffectLayout.Place(monitor, 156, 68, "left", []);
        var choices = new Random(11);
        for (var i = 0; i < 250; i++)
        {
            var next = EffectLayout.Place(monitor, 156, 68, null, [placements[4]], tap, choices);
            Contained(next);
            Assert.True(Math.Abs(tap.X - next.X) >= monitor.Pixels(tap.Width) ||
                Math.Abs(tap.Y - next.Y) >= monitor.Pixels(tap.Height));
            tap = next;
        }
    }
}
