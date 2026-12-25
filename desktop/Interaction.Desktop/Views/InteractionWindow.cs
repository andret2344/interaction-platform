using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Interaction.Core;
using Interaction.Desktop.Platform;
using static Interaction.Desktop.Views.Design;

namespace Interaction.Desktop.Views;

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
    private readonly Button? _accept;
    private readonly ProgressBar _progress;
    private long _deadline;
    private TextBlock? _counter;
    private bool _executing;
    private bool _closed;
    private bool _accepting;
    private bool _answered;
    private bool _audioPlayed;
    private object _result = new { };
    private string L(string en, string pl) => _host.Prefs.L(en, pl);
    private string Field(string key) => _spec.Config.GetProperty(key).GetString()!;
    public string Summary => ModuleName + " · " + Source;
    public string Phase => _invitation == null ? L("Preview", "Podgląd") : _executing ? L("In progress", "W toku")
        : _accepting ? L("Confirming", "Sprawdzanie") : L("Invitation", "Zaproszenie");
    public string ActivityKey => (_invitation?.Request.Id ?? "preview") + Phase;
    private string Source => _invitation == null ? L("Local preview", "Podgląd lokalny") :
        (_invitation.Grant.Source == "link" ? L("Guest via ", "Gość przez ") :
            _invitation.Request.RunId != null ? L("Flow · @", "Scenariusz · @") : "@") + _invitation.Grant.Sender;
    private string ModuleName => _host.Catalog.Interactions[_spec.Kind].Title.In(_host.Prefs.Locale)
        + (_spec.Kind == "sound" ? " · " + ApprovedAudio.Title(Field("clip"), _host.Prefs) : "");
    private string ConsentNote => _spec.Kind switch
    {
        "quiz" or "choice" => L("Your answer will be shared with the sender.", "Twój wybór zostanie przekazany nadawcy."),
        "typing" => L("What you type stays on this device. Only completion is shared.", "Wpisany tekst zostaje tutaj. Nadawca widzi tylko, czy zadanie jest ukończone."),
        "click" => L("The sender will see the final click count.", "Nadawca zobaczy końcową liczbę kliknięć."),
        "points" => PointsNote(_spec.Config.GetProperty("amount").GetInt32()),
        "task" when _invitation is { Grant.AllowFlows: true, Request.RunId: null } =>
            L("Finishing may start an approved flow. Each new invitation still needs your consent.",
                "Ukończenie może uruchomić dozwolony scenariusz. Każde zaproszenie wymaga Twojej zgody."),
        "sound" => L("This will play a short sound at your device volume.", "Usłyszysz krótki dźwięk z głośnością ustawioną na urządzeniu."),
        _ => L("Would you like to start this interaction?", "Czy chcesz rozpocząć tę interakcję?"),
    };
    private string PointsNote(int amount) => L(amount == 1
        ? "You can review and accept +1 point."
        : $"You can review and accept +{amount} points.",
        $"Możesz sprawdzić i przyjąć +{amount} pkt.");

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
        Title = (invitation == null ? L("Preview", "Podgląd") + " · " + ModuleName : L("Invitation", "Zaproszenie"))
            + " · " + Brand.Name;
        Icon = StatusTray.Icon("app");
        MinHeight = 260;
        MinWidth = 390;
        FitWindow(this, invitation == null && spec.Kind == "overlay" ? 580 : 490,
            invitation == null ? DisplayHeight : _spec.Kind is "task" or "typing" or "sound" ? 344 : 308);
        ScalingChanged += (_, _) =>
        {
            if (IsVisible && WindowState == WindowState.Normal) FitWindow(this, Width, Height);
        };
        void OnDisplaysChanged(object? sender, EventArgs args) => RestoreBounds(this);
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
        if (invitation != null)
        {
            _accept = _ui.Button(L("Accept", "Przyjmij"), () => _ = Accept(), "primary", "check");
            // Ignore clicks already in motion when an invitation appears. Decline, Stop and X work immediately.
            _accept.IsEnabled = false;
            var decline = _ui.Button(L("Decline", "Odrzuć"), Cancel);
            var prefix = invitation.Request.Randomized ? L("Surprise · ", "Niespodzianka · ") : "";
            var prompt = _ui.Title(prefix + ModuleName + $"  ·  {_spec.Duration} s", 21);
            _body.Content = Stack(12, prompt, _ui.Note(ConsentNote),
                Row(10, _accept, decline));
        }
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
            if (invitation == null) Begin();
            else _elapsed.Start();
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
            var endX = start.X + Scale(w.Width + 12);
            var endY = start.Y + Scale(w.Height + 48);
            return (double)Math.Max(0, Math.Min(endX, candidate.X + width) - Math.Max(start.X, candidate.X)) *
                Math.Max(0, Math.Min(endY, candidate.Y + height) - Math.Max(start.Y, candidate.Y));
        });
        WindowStartupLocation = WindowStartupLocation.Manual;
        var slot = slots.MinBy(Covered);
        Position = slot;
        // Some window managers place new windows themselves during the initial map.
        Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (!_closed && !_accepting && IsVisible) Position = slot;
        }, DispatcherPriority.Loaded);
    }

    public void Refresh(Invitation current)
    {
        if (!_executing || current.Request.Status == "executing")
            _deadline = current.Request.Deadline;
    }

    private async Task Accept()
    {
        if (_closed || _accepting || _accept?.IsEnabled != true || _invitation == null || _host.Client == null || Now >= _deadline) return;
        _accepting = true;
        _host.Main.Refresh();
        _body.Content = _ui.Note(L("Confirming permission…", "Sprawdzanie uprawnień…"));
        var started = await _host.Client.AcceptAsync(_invitation.Request);
        if (_closed) return;
        if (started == null || started.Deadline <= Now) { Cancel(); return; }
        _deadline = started.Deadline;
        Begin();
    }

    private void Begin()
    {
        _executing = true;
        _elapsed.Restart();
        if (_invitation != null) _host.Main.Refresh();
        ShowActivated = true;
        if (_invitation != null)
        {
            var width = _spec.Kind == "overlay" ? 580 : 490;
            if (Screens.ScreenFromWindow(this) is { } screen)
            {
                var area = screen.WorkingArea;
                var right = area.Right - (int)Math.Ceiling((width + 16) * screen.Scaling);
                var bottom = area.Bottom - (int)Math.Ceiling((DisplayHeight + 48) * screen.Scaling);
                Position = new PixelPoint(Math.Max(area.X, Math.Min(Position.X, right)),
                    Math.Max(area.Y, Math.Min(Position.Y, bottom)));
            }
            FitWindow(this, width, DisplayHeight);
        }
        var section = Stack(14, _ui.Title(ModuleName, 18));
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
                section.Children.Add(_ui.Button(L("Mark as done", "Oznacz jako wykonane"), () => Finish(new { }), "primary", "check"));
                break;
            case "points":
                section.Children.Add(_ui.Title("+" + _spec.Config.GetProperty("amount").GetInt32(), 32));
                section.Children.Add(_ui.Text(Field("label"), 16));
                section.Children.Add(_ui.Button(_invitation == null ? L("Finish preview", "Zakończ podgląd") : L("Accept points", "Przyjmij punkty"),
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
        if ((_invitation != null && (Now >= _deadline || _host.Client?.Gate.Fresh != true)) || _host.Paused)
        {
            Cancel();
            return;
        }
        if (!_executing && !_accepting && _accept is { IsEnabled: false } && _elapsed.ElapsedMilliseconds >= 500)
            _accept.IsEnabled = true;
        var remaining = _executing ? _spec.Duration - _elapsed.Elapsed.TotalSeconds : _deadline - Now;
        if (_invitation != null) remaining = Math.Min(remaining, _deadline - Now);
        _progress.Value = Math.Clamp(remaining / (_executing ? _spec.Duration : 30.0), 0, 1);
        _time.Text = TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling(remaining))).ToString(remaining > 3599 ? @"h\:mm\:ss" : @"mm\:ss");
        if (_counter != null) _counter.Text = _time.Text;
        if (remaining > 0) return;
        if (_executing && (_answered || _audioPlayed || _spec.Kind is "message" or "overlay" or "reaction" or "countdown" or "focus"))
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
        if (_invitation != null) _host.Client?.Dismiss(_invitation.Request, !_executing && !_accepting);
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
