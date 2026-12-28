using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using YoursRemotely.Core;
using YoursRemotely.Desktop.Platform;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

/// <summary>A regular, dismissible app window. No capture, global hooks or always-on-top behavior.</summary>
internal sealed class InteractionWindow : Window
{
    private readonly AppHost _host;
    private readonly Design _ui;
    private readonly InteractionSpec _spec;
    private readonly Invitation? _invitation;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _elapsed = new();
    private readonly ContentControl _body = new();
    private readonly TextBlock _time;
    private readonly ProgressBar _progress;
    private long _deadline;
    private TextBlock? _counter;
    private bool _closed;
    private bool _answered;
    private bool _audioPlayed;
    private object _result = new { };
    private string L(string en, string pl) => _host.Prefs.L(en, pl);
    private string Field(string key) => _spec.Config.GetProperty(key).GetString()!;
    public string Summary => ModuleName + " · " + Source;
    public string Phase => _invitation == null ? L("Preview", "Podgląd") : L("In progress", "W toku");
    public string ActivityKey => (_invitation?.Request.Id ?? "preview") + Phase;
    private string Source => _invitation == null ? L("Local preview", "Podgląd lokalny") :
        (_invitation.Grant.Source == "link" ? L("Guest via ", "Gość przez ") :
            _invitation.Request.RunId != null ? L("Flow · @", "Scenariusz · @") : "@") + _invitation.Grant.Sender;
    private string ModuleName => _host.Catalog.Interactions[_spec.Kind].Title.In(_host.Prefs.Locale)
        + (_spec.Kind == "sound" ? " · " + ApprovedAudio.Title(Field("clip"), _host.Prefs) : "");
    private long Now => _host.Client?.Gate.CurrentTime ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private double DisplayHeight => _spec.Kind switch
    {
        "quiz" or "choice" => 540,
        "typing" or "task" or "points" or "message" => 395,
        "overlay" => 276,
        _ => 365
    };

    public InteractionWindow(AppHost host, InteractionSpec spec, Invitation? invitation)
    {
        _host = host;
        _ui = host.Ui;
        _spec = spec;
        _invitation = invitation;
        _deadline = invitation?.Request.Deadline ?? long.MaxValue;
        // Identify private previews for screen readers without putting remote content in a taskbar title.
        Title = (invitation == null ? L("Preview", "Podgląd") + " · " + ModuleName : L("Interaction", "Interakcja"))
            + " · " + Brand.Name;
        Icon = StatusTray.Icon("app");
        MinHeight = 260;
        MinWidth = 390;
        FitWindow(this, spec.Kind == "overlay" ? 580 : 490, DisplayHeight);
        void Refit() => Dispatcher.UIThread.Post(() => RestoreBounds(this), DispatcherPriority.Loaded);
        ScalingChanged += (_, _) => Refit();
        void OnDisplaysChanged(object? sender, EventArgs args) => Refit();
        Screens.Changed += OnDisplaysChanged;
        Closed += (_, _) => Screens.Changed -= OnDisplaysChanged;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowActivated = invitation == null;
        Background = _ui.Surface;
        Foreground = _ui.Ink;
        _time = _ui.Note("");
        _progress = new ProgressBar { Height = 4, Minimum = 0, Maximum = 1, Value = 1, Foreground = _ui.AccentFill };
        var heading = Columns("Auto,*,Auto", 10, Logo(26), _ui.Text(Source, 13, _ui.Accent, FontWeight.SemiBold), _time);
        var stop = _ui.Button(L("Emergency stop", "Zatrzymaj wszystko"), host.EmergencyStop, "stop", "stop");
        var dismiss = _ui.Button(L("Dismiss", "Zamknij"), Cancel, "soft");
        dismiss.IsCancel = false;
        var layout = Rows("Auto,Auto,*,Auto", 12, heading, _progress, new ScrollViewer { Content = _body },
            Columns("Auto,*,Auto", 0, dismiss, new Border(), stop));
        layout.Margin = new Thickness(22);
        Content = layout;
        KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) { args.Handled = true; Cancel(); }
        };
        Closing += (_, args) =>
        {
            if (_closed) return;
            args.Cancel = true;
            Dispatcher.UIThread.Post(Cancel);
        };
        Opened += (_, _) =>
        {
            Refit();
            Begin();
            if (_closed) return;
            _timer.Tick += (_, _) => Tick();
            _timer.Start();
            Tick();
        };
    }

    public void ShowHere()
    {
        if (_closed) return;
        WindowState = WindowState.Normal;
        Show();
        RestoreBounds(this);
        Activate();
        Focus();
    }

    /** Keep existing controls still and put subsequent windows where they cover the least existing content. */
    public void PlaceBeside(IEnumerable<InteractionWindow> others)
    {
        var visible = others.Where(w => w.IsVisible && w.WindowState != WindowState.Minimized).ToArray();
        if (visible.Length == 0) return;
        var screen = Screens.ScreenFromWindow(visible[0]) ?? Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen == null) return;
        FitWindow(this, Width, Height, screen);
        var area = screen.WorkingArea;
        int Scale(double units) => (int)Math.Ceiling(units * screen.Scaling);
        var width = Scale(Width + 12);
        var height = Scale(Height + 48);
        var left = area.X + Scale(8);
        var top = area.Y + Scale(8);
        var right = Math.Max(left, area.Right - width - Scale(8));
        var bottom = Math.Max(top, area.Bottom - height - Scale(8));
        var slots = new[] { new PixelPoint(right, top), new PixelPoint(left, bottom),
            new PixelPoint(left, top), new PixelPoint(right, bottom) };
        double Covered(PixelPoint candidate) => visible.Sum(w =>
        {
            var start = w.Position;
            var size = w.FrameSize ?? new Size(w.Width + 16, w.Height + 48);
            var endX = start.X + (int)Math.Ceiling(size.Width * w.RenderScaling);
            var endY = start.Y + (int)Math.Ceiling(size.Height * w.RenderScaling);
            return (double)Math.Max(0, Math.Min(endX, candidate.X + width) - Math.Max(start.X, candidate.X)) *
                Math.Max(0, Math.Min(endY, candidate.Y + height) - Math.Max(start.Y, candidate.Y));
        });
        WindowStartupLocation = WindowStartupLocation.Manual;
        var slot = slots.MinBy(Covered);
        Position = slot;
        // Some window managers place new windows themselves during the initial map.
        Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (!_closed && IsVisible)
            {
                Position = slot;
                RestoreBounds(this);
            }
        }, DispatcherPriority.Loaded);
    }

    public void Refresh(Invitation current) => _deadline = Math.Min(current.Request.Deadline, _deadline);

    private bool Authorized => !_host.Paused && !_host.Exiting && (_invitation == null ||
        (Now < _deadline && _host.Client?.Gate.IsCurrent(_invitation.Request.Id, _invitation.Request.Generation) == true));

    private void Begin()
    {
        if (_closed) return;
        if (!Authorized) { Cancel(); return; }
        _elapsed.Restart();
        // Ignore an incidental click as the window is mapped. Dismiss, Escape and Stop work from the first frame.
        _body.IsEnabled = _invitation == null;
        var prefix = _invitation?.Request.Randomized == true ? L("Surprise · ", "Niespodzianka · ") : "";
        var section = Stack(14, _ui.Title(prefix + ModuleName, 18));
        switch (_spec.Kind)
        {
            case "message":
                section.Children.Add(_ui.Text(Field("text"), 19));
                section.Children.Add(Done());
                break;
            case "overlay":
                var color = Field("tone") switch { "mint" => "#ccf7e3", "sunset" => "#ffe3cf", _ => "#d5edff" };
                section.Children.Add(_ui.Card(_ui.Text(Field("text"), 20, Brush("#17233e"), FontWeight.SemiBold), 17, Brush(color)));
                break;
            case "sound":
                var audio = _ui.Note(L("Playing a built-in sound…", "Odtwarzanie wbudowanego dźwięku…"));
                section.Children.Add(audio);
                _ = Play(audio);
                break;
            case "reaction":
                section.Children.Add(new ReactionView(Field("symbol"), _host.Prefs.ReducedMotion));
                break;
            case "typing":
                var phrase = Field("phrase");
                section.Children.Add(_ui.Text(phrase, 19, _ui.Accent, FontWeight.SemiBold));
                var instruction = L("Copy the phrase here", "Przepisz tekst tutaj");
                var input = new TextBox { PlaceholderText = instruction, MaxLength = 200 };
                AutomationProperties.SetName(input, instruction);
                var done = Done();
                done.IsEnabled = false;
                input.TextChanged += (_, _) => done.IsEnabled = string.Equals(input.Text, phrase, StringComparison.Ordinal);
                section.Children.Add(input);
                section.Children.Add(_ui.Note(_invitation == null
                    ? L("This practice stays on this computer.", "To ćwiczenie zostaje na tym komputerze.")
                    : L("Only completion is shared.", "Udostępniamy tylko informację o ukończeniu.")));
                section.Children.Add(done);
                break;
            case "focus":
            case "countdown":
                section.Children.Add(_ui.Text(Field("label"), 18));
                _counter = _ui.Title("", 42);
                section.Children.Add(_counter);
                section.Children.Add(_ui.Note(L("You can leave at any time.", "Możesz zakończyć w dowolnej chwili.")));
                break;
            case "quiz":
            case "choice":
                Choices(section);
                break;
            case "click":
                var target = _spec.Config.GetProperty("target").GetInt32();
                var clicks = 0;
                Button tap = null!;
                string TapLabel() => L($"Tap  ·  {clicks} / {target}", $"Kliknij  ·  {clicks} / {target}");
                tap = _ui.Button(TapLabel(), () =>
                {
                    clicks++;
                    var label = TapLabel();
                    tap.Content = label;
                    AutomationProperties.SetName(tap, label);
                    if (clicks == target) Finish(new { count = clicks });
                }, "primary");
                tap.Height = 88;
                tap.HorizontalAlignment = HorizontalAlignment.Stretch;
                section.Children.Add(tap);
                break;
            case "task":
                section.Children.Add(_ui.Text(Field("text"), 19));
                if (_invitation is { Grant.AllowFlows: true, Request.RunId: null })
                    section.Children.Add(_ui.Note(L("Finishing may start an authorized flow.", "Ukończenie może uruchomić dozwolony scenariusz.")));
                section.Children.Add(_ui.Button(L("Mark as done", "Oznacz jako wykonane"), () => Finish(new { }), "primary", "check"));
                break;
            case "points":
                section.Children.Add(_ui.Title("+" + _spec.Config.GetProperty("amount").GetInt32(), 32));
                section.Children.Add(_ui.Text(Field("label"), 16));
                section.Children.Add(_ui.Button(_invitation == null ? L("Finish preview", "Zakończ podgląd") : L("Done", "Gotowe"),
                    () => Finish(new { }), "primary", "check"));
                break;
            default:
                Cancel();
                return;
        }
        _body.Content = section;
        Tick();
    }

    private async Task Play(TextBlock audio)
    {
        var success = await ApprovedAudio.Play(Field("clip"), _stop.Token);
        if (_closed) return;
        _audioPlayed = success;
        audio.Text = success ? L("Sound played.", "Odtworzono dźwięk.") :
            L("Audio is busy or unavailable.", "Odtwarzanie jest zajęte lub niedostępne.");
    }

    private Button Done() => _ui.Button(L("Done", "Gotowe"), () => Finish(_result), "primary", "check");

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
                if (_answered) return;
                _answered = true;
                _result = new { index = choice };
                if (_spec.Kind == "choice") { Finish(_result); return; }
                var answer = _spec.Config.GetProperty("answer").GetInt32();
                var correct = answer == choice;
                buttons.Children.Clear();
                buttons.Children.Add(_ui.Text(correct ? L("Correct!", "Brawo!") :
                    L("The answer is ", "Odpowiedź to ") + _spec.Config.GetProperty("options")[answer].GetString(),
                    17, correct ? _ui.Success : _ui.Ink));
                buttons.Children.Add(Done());
            }, "accent");
            option.Content = _ui.Text(value.GetString()!, 14, _ui.Accent);
            option.HorizontalAlignment = HorizontalAlignment.Stretch;
            buttons.Children.Add(option);
        }
        section.Children.Add(buttons);
        section.Children.Add(_ui.Note(_invitation == null
            ? L("Your selection stays on this computer.", "Twój wybór zostaje na tym komputerze.")
            : L("Your selection is shared with the sender.", "Twój wybór zostanie przekazany nadawcy.")));
    }

    private void Tick()
    {
        if (_closed) return;
        if (!Authorized)
        {
            Cancel();
            return;
        }
        if (!_body.IsEnabled && _elapsed.ElapsedMilliseconds >= 500) _body.IsEnabled = true;
        var remaining = _spec.Duration - _elapsed.Elapsed.TotalSeconds;
        if (_invitation != null) remaining = Math.Min(remaining, _deadline - Now);
        _progress.Value = Math.Clamp(remaining / _spec.Duration, 0, 1);
        _time.Text = TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling(remaining))).ToString(remaining > 3599 ? @"h\:mm\:ss" : @"mm\:ss");
        if (_counter != null) _counter.Text = _time.Text;
        if (remaining > 0) return;
        if (_answered || _audioPlayed || _spec.Kind is "message" or "overlay" or "reaction" or "countdown" or "focus" or "points")
            Finish(_result);
        else Cancel();
    }

    private void Finish(object result)
    {
        if (_closed) return;
        CloseWindow();
        _ = Report(result);
    }

    private async Task Report(object result)
    {
        var receiver = _host.Client;
        var completed = _invitation == null || (receiver != null && await receiver.CompleteAsync(_invitation.Request, result));
        if (_host.Client != receiver || _host.Exiting) return;
        _host.Receipt(this, _spec.Kind, completed ? ReceiptStatus.Completed : ReceiptStatus.Unconfirmed);
    }

    public void Cancel()
    {
        if (_closed) return;
        CloseWindow();
        if (_invitation != null) _host.Client?.Dismiss(_invitation.Request);
        _host.Receipt(this, _spec.Kind, ReceiptStatus.Dismissed);
    }

    public void End()
    {
        if (_closed) return;
        CloseWindow();
        _host.Receipt(this, _spec.Kind, ReceiptStatus.Stopped);
    }

    private void CloseWindow()
    {
        _closed = true;
        _timer.Stop();
        _stop.Cancel();
        _stop.Dispose();
        Close();
    }
}
