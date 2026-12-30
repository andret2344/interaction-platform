using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;

namespace YoursRemotely.Desktop.Views;

/// <summary>Emoji only. Reduced motion freezes the layout and creates no animation timer.</summary>
internal sealed class ReactionView : Canvas
{
    private readonly record struct Particle(TextBlock Glyph, double X, double Y, double Size, double Speed, double Phase);
    private readonly Particle[] _particles;
    private readonly Stopwatch _clock = new();
    private readonly bool _falling;

    public ReactionView(string symbol, string motion, bool still)
    {
        ClipToBounds = true;
        _falling = motion == "avalanche";
        _particles = new Particle[_falling ? 24 : 14];
        var random = Random.Shared;
        for (var i = 0; i < _particles.Length; i++)
        {
            var size = random.Next(32, 69);
            var glyph = EffectStyle.Glyph(symbol, size);
            // Stratify the initial positions so the first frame already spans the screen.
            var x = (i + random.NextDouble()) / _particles.Length;
            var y = (i * .618034 + random.NextDouble() * .1) % 1;
            _particles[i] = new(glyph, x, y, size, .22 + random.NextDouble() * .16, random.NextDouble() * Math.Tau);
            Children.Add(glyph);
        }
        SizeChanged += (_, _) => Frame();
        if (still) return;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) => Frame();
        AttachedToVisualTree += (_, _) => { _clock.Restart(); timer.Start(); };
        DetachedFromVisualTree += (_, _) => { timer.Stop(); _clock.Stop(); };
    }

    private void Frame()
    {
        var t = _clock.Elapsed.TotalSeconds;
        foreach (var p in _particles)
        {
            var w = Math.Max(0, Bounds.Width - p.Size * 1.45);
            var h = Math.Max(0, Bounds.Height - p.Size * 1.45);
            var phase = p.Phase + t * 1.6;
            var x = p.X * w + 22 * Math.Sin(phase);
            double y;
            if (_falling && _clock.IsRunning)
            {
                y = (p.Y + t * p.Speed) % 1 * (Bounds.Height + p.Size * 1.5) - p.Size * 1.5;
            }
            else
            {
                y = Math.Clamp(p.Y * h + 18 * Math.Cos(phase), 0, h);
                p.Glyph.Opacity = .85 + .15 * Math.Sin(phase);
            }
            SetLeft(p.Glyph, Math.Clamp(x, 0, w));
            SetTop(p.Glyph, y);
        }
    }
}
