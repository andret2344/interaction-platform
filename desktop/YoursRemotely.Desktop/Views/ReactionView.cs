using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace YoursRemotely.Desktop.Views;

internal sealed class ReactionView : Control
{
    private readonly string _symbol;
    private readonly bool _still;
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Geometry _figure;
    private readonly IBrush[] _colors = [Design.Brush("#ff5a82"), Design.Brush("#ffc44d"), Design.Brush("#7652ed"), Design.Brush("#2acd9e")];

    public ReactionView(string symbol, bool still)
    {
        _symbol = symbol;
        _still = still;
        Height = 142;
        ClipToBounds = true;
        _figure = StreamGeometry.Parse(symbol switch
        {
            "heart" => "M0 33 C-68 -5 -25 -53 0 -22 C25 -53 68 -5 0 33 Z",
            "star" => "M0 -37 L11 -13 38 -10 18 8 24 34 0 21 -24 34 -18 8 -38 -10 -11 -13 Z",
            "clap" => "M-19 22 Q-28 15 -31 3 L-34 -8 Q-31 -13 -27 -9 L-21 0 -21 -24 Q-19 -30 -14 -26 L-12 -6 -11 -33 Q-7 -38 -4 -33 L-3 -7 -1 -30 Q4 -35 6 -29 L6 -5 9 -20 Q14 -23 16 -18 L16 4 Q16 18 8 23 L8 32 -17 32 Z",
            _ => "M0 -38 Q4 -5 33 0 Q4 5 0 38 Q-4 5 -33 0 Q-4 -5 0 -38 Z"
        });
        _timer.Tick += (_, _) => InvalidateVisual();
        AttachedToVisualTree += (_, _) =>
        {
            if (!_still) { _clock.Restart(); _timer.Start(); }
        };
        DetachedFromVisualTree += (_, _) => { _clock.Stop(); _timer.Stop(); };
    }

    public override void Render(DrawingContext context)
    {
        var t = _still ? 0.3 : _clock.Elapsed.TotalSeconds;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        for (var i = 0; i < 16; i++)
        {
            var a = Math.Tau * i / 16;
            var phase = (t * 0.7 + i * 0.13) % 1;
            var radius = 38 + 38 * phase;
            var pos = new Point(center.X + 1.5 * Math.Cos(a) * radius, center.Y + Math.Sin(a) * radius);
            var size = 1.7 + 2.5 * Math.Sin(Math.PI * phase);
            context.DrawEllipse(_colors[i % 4], null, pos, size, size);
        }
        var scale = 1 + .11 * Math.Sin(t * 7);
        var rotation = .12 * Math.Sin(t * 5);
        var matrix = Matrix.CreateScale(scale, scale) * Matrix.CreateRotation(rotation) *
            Matrix.CreateTranslation(center.X, center.Y - 4 * Math.Sin(t * 3));
        if (_symbol == "clap")
        {
            using (context.PushTransform(Matrix.CreateRotation(.4) * Matrix.CreateTranslation(12, -3) * matrix))
                context.DrawGeometry(Design.Brush("#e38639"), null, _figure);
            matrix = Matrix.CreateRotation(.2 + .3 * Math.Sin(t * 9)) * matrix;
        }
        using (context.PushTransform(matrix))
            context.DrawGeometry(_colors[_symbol == "heart" ? 0 : 1], null, _figure);
    }
}
