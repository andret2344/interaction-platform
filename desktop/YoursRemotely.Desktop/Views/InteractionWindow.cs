using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using YoursRemotely.Core;
using YoursRemotely.Desktop.Platform;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

/// <summary>A borderless visual host. Lifetime, authorization and cancellation belong to the session.</summary>
internal sealed class InteractionWindow : Window
{
    private readonly AppHost _host;
    private readonly InteractionSession _session;
    private readonly InteractionSpec _spec;
    private readonly Invitation? _invitation;
    private readonly Design _ui;
    private readonly bool _passive, _full;
    private readonly Control _effect;
    private readonly TextBlock _time;
    private Bitmap? _pixels;
    private TextBox? _typing;
    private WindowBounds? _location;
    private DisplayArea _display;
    private bool _retired;
    public bool CanFocusEffect => !_passive;
    public object? Answer { get; private set; }
    private string L(string en, string pl) => _host.Prefs.L(en, pl);
    private string Field(string key, string fallback = "") =>
        _spec.Config.TryGetProperty(key, out var value) ? value.GetString()! : fallback;

    public InteractionWindow(AppHost host, InteractionSession session, InteractionSpec spec, Invitation? invitation)
    {
        _host = host;
        _session = session;
        _ui = host.Ui;
        _spec = spec;
        _invitation = invitation;
        _passive = spec.Kind is "message" or "overlay" or "reaction" or "image_overlay" or "focus" or "countdown";
        _full = spec.Kind == "image_overlay" || (spec.Kind == "reaction" && Field("motion", "solo") != "solo");
        Title = (session.Local ? L("Preview", "Podgląd") + " · " + session.Name : L("Interaction", "Interakcja")) + " · " + Brand.Name;
        Icon = StatusTray.Icon("app");
        WindowDecorations = WindowDecorations.None;
        CanResize = CanMinimize = CanMaximize = false;
        ShowInTaskbar = false;
        ShowActivated = session.Local && spec.Kind == "typing";
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = _passive;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        _time = _ui.Title("", 15);
        _effect = CreateEffect();
        _effect.IsEnabled = _passive || session.Local;
        Content = _effect;
        ScalingChanged += (_, _) => QueueRefit();
        Screens.Changed += ScreensChanged;
        Opened += (_, _) =>
        {
            QueueRefit();
            if (ShowActivated) _typing?.Focus();
        };
        Closing += (_, args) =>
        {
            // The overlay has no individual window chrome. Stop controls live in the app and tray.
            // Never veto system shutdown, application exit, withdrawal or the session timer.
            if (!_retired && args.CloseReason == WindowCloseReason.WindowClosing) args.Cancel = true;
        };
        Closed += (_, _) =>
        {
            Screens.Changed -= ScreensChanged;
            _pixels?.Dispose();
            _pixels = null;
            if (!_retired) { _retired = true; session.Cancel(); }
        };
    }

    public bool Present()
    {
        if (!ArrangeEffect()) return false;
        if (_full)
        {
            // Never cover a display with a solid rectangle if transparency is unavailable.
            Width = Height = 1;
        }
        Show();
        if (_passive && !PassiveSurface.MakeClickThrough(this)) return false;
        if (_full && ActualTransparencyLevel == WindowTransparencyLevel.None) return false;
        return ArrangeEffect();
    }

    private void ScreensChanged(object? sender, EventArgs args) => QueueRefit();
    private void QueueRefit() => Dispatcher.UIThread.Post(() =>
    {
        if (!_retired && IsVisible && !ArrangeEffect()) _session.Cancel();
    }, DispatcherPriority.Loaded);

    private bool ArrangeEffect(bool moveTap = false)
    {
        var screen = Screens.ScreenFromWindow(_host.Main) ?? Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen == null) return false;
        var area = Area(screen);
        if (!area.Usable) return false;
        WindowBounds bounds;
        if (_full)
        {
            var frame = screen.Bounds;
            bounds = new WindowBounds(frame.X, frame.Y, frame.Width / area.Scale, frame.Height / area.Scale);
        }
        else
        {
            var available = new Size(area.Width / area.Scale, area.Height / area.Scale);
            var (width, height) = _spec.Kind switch
            {
                "message" or "overlay" => BannerSize(available),
                "reaction" => (192d, 192d),
                "click" => (156d, 68d),
                "focus" or "countdown" => (396d, 172d),
                "task" => (420d, 248d),
                "typing" => (470d, 272d),
                _ => (472d, Math.Min(548, 211 + _spec.Config.GetProperty("options").GetArrayLength() * 64d)),
            };
            var occupied = _host.ActiveEffects.Select(effect => effect.Surface)
                .Where(w => w != null && w != this && !w._full && w._display == area && w._location != null)
                .Select(w => w!._location!.Value).ToArray();
            if (!moveTap && _display == area && _location is { } current)
                bounds = current;
            else bounds = EffectLayout.Place(area, width, height, Field("position") is { Length: > 0 } spot ? spot : null,
                occupied, moveTap ? _location : null);
        }
        _display = area;
        _location = bounds;
        Width = bounds.Width;
        Height = bounds.Height;
        Position = new PixelPoint(bounds.X, bounds.Y);
        return true;
    }

    private (double Width, double Height) BannerSize(Size available)
    {
        var count = Field("text").Length;
        var large = _spec.Kind == "overlay" || count <= 12;
        var width = Math.Min(large ? 900 : 660, available.Width * (large ? .52 : .58));
        var height = Math.Min(large ? 450 : 338, available.Height * (large ? .4 : .37));
        return (width, height);
    }

    public void ShowHere()
    {
        if (_retired) return;
        _ = ArrangeEffect();
        if (_passive) return;
        Activate();
        _typing?.Focus();
    }

    public void Retire()
    {
        if (_retired) return;
        _retired = true;
        Screens.Changed -= ScreensChanged;
        Close();
    }

    public void Tick()
    {
        if (_retired) return;
        if (_full && ActualTransparencyLevel == WindowTransparencyLevel.None) { _session.Cancel(); return; }
        if (!_effect.IsEnabled && _session.CanInteract) _effect.IsEnabled = true;
        if (_session.HasClock && _time.IsVisible) _time.Text = _session.Clock;
    }

    private Control CreateEffect()
    {
        switch (_spec.Kind)
        {
            case "message":
            case "overlay":
                return Banner();
            case "image_overlay":
                _pixels = LocalImage.ToBitmap(Field("image"));
                return new Image
                {
                    Source = _pixels, Opacity = _spec.Config.GetProperty("opacity").GetInt32() / 100d,
                    Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                };
            case "reaction":
                var motion = Field("motion", "solo");
                return motion == "solo" ? EffectStyle.Glyph(Field("symbol"), 120)
                    : new ReactionView(Field("symbol"), motion, _host.Prefs.ReducedMotion);
            case "click":
                return Tap();
            case "countdown":
            case "focus":
                _time.FontSize = 46;
                _time.Foreground = Brushes.White;
                _time.HorizontalAlignment = HorizontalAlignment.Center;
                var label = _ui.Text(Field("label"), 19, Brushes.White, FontWeight.SemiBold);
                label.TextAlignment = TextAlignment.Center;
                return new Border { Background = EffectStyle.Background("glass"), CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(18), Child = Stack(6, label, _time) };
            default:
                return Challenge();
        }
    }

    private Border Banner()
    {
        var style = Field("tone", "glass");
        var text = Field("text");
        var size = text.Length switch { <= 4 => 204, <= 12 => 114, <= 28 => 78, <= 72 => 58, <= 110 => 48, _ => 30 };
        var body = _ui.Text(text, size, EffectStyle.Ink(style), FontWeight.SemiBold);
        body.TextAlignment = TextAlignment.Center;
        body.MaxWidth = _spec.Kind == "overlay" || text.Length <= 12 ? 810 : 610;
        var fit = new Viewbox { Child = body, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        return new Border
        {
            Background = EffectStyle.Background(style), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(28, 18), Child = fit,
        };
    }

    private Button Tap()
    {
        var target = _spec.Config.GetProperty("target").GetInt32();
        var taps = 0;
        string Caption() => L("Tap", "Kliknij") + $"  {taps} / {target}";
        Button button = null!;
        button = _ui.Button(Caption(), () =>
        {
            if (!_session.CanInteract) return;
            if (++taps == target) { _session.Respond(new { count = taps }); return; }
            button.Content = Caption();
            AutomationProperties.SetName(button, Caption());
            if (!ArrangeEffect(true)) _session.Cancel();
        }, "primary");
        button.FontSize = 17;
        button.CornerRadius = new CornerRadius(34);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.VerticalAlignment = VerticalAlignment.Stretch;
        return button;
    }

    private Border Challenge()
    {
        _time.IsVisible = _session.HasClock;
        var section = Stack(13, Columns("*,Auto", 10, _ui.Text(_session.Summary, 13, _ui.Muted), _time));
        switch (_spec.Kind)
        {
            case "typing":
                var phrase = Field("phrase");
                section.Children.Add(_ui.Text(phrase, 19, _ui.Ink, FontWeight.SemiBold));
                var instruction = L("Copy the phrase here", "Przepisz tekst tutaj");
                _typing = new TextBox { PlaceholderText = instruction, MaxLength = 200, TextWrapping = TextWrapping.Wrap, IsUndoEnabled = false };
                AutomationProperties.SetName(_typing, instruction);
                _typing.TextChanged += (_, _) =>
                {
                    if (string.Equals(_typing.Text, phrase, StringComparison.Ordinal)) _session.Respond(new { });
                };
                section.Children.Add(_typing);
                if (!_session.Local) section.Children.Add(_ui.Note(L("Only completion is shared.", "Udostępniamy tylko informację o ukończeniu.")));
                break;
            case "task":
                section.Children.Add(_ui.Text(Field("text"), 19));
                if (_invitation is { Grant.AllowFlows: true, Request.RunId: null })
                    section.Children.Add(_ui.Note(L("Finishing may start an authorized flow.", "Ukończenie może uruchomić dozwolony scenariusz.")));
                section.Children.Add(_ui.Button(L("Mark as done", "Oznacz jako wykonane"), () => _session.Respond(new { }), "primary", "check"));
                break;
            case "quiz":
            case "choice":
                Choices(section);
                break;
            default: throw new InvalidOperationException("Unsupported interaction");
        }
        return new Border { Background = _ui.Surface, CornerRadius = new CornerRadius(18),
            BorderBrush = _ui.Line, BorderThickness = new Thickness(1),
            Child = new ScrollViewer { Content = section, Padding = new Thickness(20) } };
    }

    private void Choices(StackPanel section)
    {
        section.Children.Add(_ui.Text(Field("question"), 17, _ui.Ink, FontWeight.SemiBold));
        var index = 0;
        var buttons = Stack(7);
        foreach (var value in _spec.Config.GetProperty("options").EnumerateArray())
        {
            var choice = index++;
            var option = _ui.Button(value.GetString()!, () =>
            {
                if (Answer != null || !_session.CanInteract) return;
                Answer = new { index = choice };
                if (_spec.Kind == "choice") { _session.Respond(Answer); return; }
                var answer = _spec.Config.GetProperty("answer").GetInt32();
                var correct = answer == choice;
                buttons.Children.Clear();
                buttons.Children.Add(_ui.Text(correct ? L("Correct!", "Brawo!") :
                    L("The answer is ", "Odpowiedź to ") + _spec.Config.GetProperty("options")[answer].GetString(),
                    17, correct ? _ui.Success : _ui.Ink));
                buttons.Children.Add(_ui.Button(L("Done", "Gotowe"), () => _session.Respond(Answer), "primary", "check"));
            }, "accent");
            option.Content = _ui.Text(value.GetString()!, 14, _ui.Accent);
            option.HorizontalAlignment = HorizontalAlignment.Stretch;
            buttons.Children.Add(option);
        }
        section.Children.Add(buttons);
        if (!_session.Local)
            section.Children.Add(_ui.Note(L("Your selection is shared with the sender.", "Twój wybór zostanie przekazany nadawcy.")));
    }
}
