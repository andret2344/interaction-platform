using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using YoursRemotely.Core;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

/// <summary>Keep the current editor (and any unfinished practice text) intact as other effects change.</summary>
internal sealed class RunningEffects(AppHost host)
{
    private readonly Design _ui = host.Ui;
    private readonly DispatcherTimer _ticker = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly List<(InteractionSession Session, TextBlock Time)> _clocks = [];
    private readonly ContentControl _list = new();
    private readonly ContentControl _practice = new() { IsVisible = false };
    private InteractionSession? _modifier;
    private string L(string en, string pl) => host.Prefs.L(en, pl);

    public Control Build()
    {
        var panel = Stack(8, _list, _practice);
        _ticker.Tick += (_, _) =>
        {
            foreach (var (session, label) in _clocks) label.Text = session.Clock;
        };
        panel.AttachedToVisualTree += (_, _) => { host.EffectsChanged += Rebuild; Rebuild(); };
        panel.DetachedFromVisualTree += (_, _) =>
        {
            host.EffectsChanged -= Rebuild;
            _ticker.Stop();
            _modifier = null;
            _practice.Content = null;
        };
        return _ui.Card(panel, 15);
    }

    private void Rebuild()
    {
        _clocks.Clear();
        var effects = host.ActiveEffects.ToArray();
        var all = _ui.Button(L("Stop all", "Wyłącz wszystkie"), host.StopAllEffects, "stop");
        all.MinHeight = 32;
        all.Padding = new Thickness(12, 6);
        all.IsVisible = effects.Length > 0;
        var title = _ui.Title(effects.Length > 0
            ? L($"Running · {effects.Length}", $"Włączone · {effects.Length}")
            : L("No active effects", "Brak aktywnych efektów"), 15);
        var items = Stack(7, Columns("*,Auto", 8, title, all));
        var active = Stack(4);
        foreach (var effect in effects)
        {
            var clock = _ui.Note(effect.HasClock ? effect.Clock : "");
            if (effect.HasClock) _clocks.Add((effect, clock));
            var name = effect.Local ? effect.Name : effect.Summary;
            var stop = _ui.Button(L("Stop", "Wyłącz"), effect.Cancel, "flat");
            stop.Background = _ui.Soft;
            stop.MinHeight = 31;
            stop.Padding = new Thickness(12, 5);
            AutomationProperties.SetName(stop, L("Stop ", "Wyłącz ") + name);
            var heading = _ui.Text(name, 14, _ui.Ink, FontWeight.SemiBold);
            var detail = effect.Kind switch
            {
                "reaction" => (Control)EffectStyle.GlyphFromText(effect.Caption, 20),
                _ => _ui.Note(effect.Caption),
            };
            var identity = Columns("Auto,*,Auto", 10, _ui.Icon(Playground.IconFor(effect.Kind), _ui.Accent, 17), heading, detail);
            active.Children.Add(ResponsiveColumns("*,Auto", 8, 320, identity, Row(12, clock, stop)));
        }
        if (effects.Length > 0)
        {
            items.Children.Add(new Border { Background = _ui.Line, Height = 1 });
            items.Children.Add(new ScrollViewer { MaxHeight = 155, Content = active });
        }
        _list.Content = items;
        if (_clocks.Count > 0) _ticker.Start(); else _ticker.Stop();

        var modifier = effects.FirstOrDefault(e => e.Kind == "keyboard_mess");
        if (modifier == _modifier) return;
        _modifier = modifier;
        _practice.IsVisible = modifier != null;
        if (modifier == null) { _practice.Content = null; return; }
        var box = new PracticeField(modifier)
        {
            MaxLength = 400, IsUndoEnabled = false, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true,
            MinHeight = 62, MaxHeight = 118, PlaceholderText = L("Try typing here…", "Spróbuj coś wpisać…"),
        };
        _practice.Content = _ui.Field(L("Practice field · stays on this device", "Pole ćwiczeń · tylko na tym urządzeniu"), box);
        if (modifier.Local) Dispatcher.UIThread.Post(() => { if (!modifier.Closed) box.Focus(); }, DispatcherPriority.Loaded);
    }

    // Only committed text in this explicitly identified field is transformed. No key events are observed.
    private sealed class PracticeField(InteractionSession session) : TextBox
    {
        protected override Type StyleKeyOverride => typeof(TextBox);

        protected override void OnTextInput(TextInputEventArgs e)
        {
            if (session.CanInteract && e.Text is { Length: > 0 } text)
            {
                var replacement = new TextInputEventArgs { Text = KeyboardMess.Transform(text), RoutedEvent = TextInputEvent, Source = this };
                base.OnTextInput(replacement);
                e.Handled = true;
            }
            else base.OnTextInput(e);
        }
    }
}
