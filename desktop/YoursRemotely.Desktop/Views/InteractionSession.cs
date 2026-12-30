using System.Diagnostics;
using Avalonia.Threading;
using YoursRemotely.Core;
using YoursRemotely.Desktop.Platform;

namespace YoursRemotely.Desktop.Views;

/// <summary>One cancellable execution. Sound, browser and practice effects need no window.</summary>
internal sealed class InteractionSession(AppHost host, InteractionSpec spec, Invitation? invitation)
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _elapsed = new();
    private long _deadline = invitation?.Request.Deadline ?? long.MaxValue;
    private readonly Receiver? _receiver = host.Client;
    public string ActivityKey { get; } = invitation?.Request.Id ?? Guid.NewGuid().ToString("N");
    public InteractionWindow? Surface { get; private set; }
    public string Kind => spec.Kind;
    public bool Closed { get; private set; }
    public bool Local => invitation == null;
    public string Name => host.Catalog.Interactions[Kind].Title.In(host.Prefs.Locale);
    public string Summary => Name + " · " + (invitation == null ? L("Local preview", "Podgląd lokalny") :
        (invitation.Grant.Source == "link" ? L("Guest via ", "Gość przez ") :
            invitation.Request.RunId != null ? L("Flow · @", "Scenariusz · @") : "@") + invitation.Grant.Sender);
    public string Phase => Local ? L("Preview", "Podgląd") : L("In progress", "W toku");
    public string Caption => Kind switch
    {
        "sound" => ApprovedAudio.Title(Field("clip"), host.Prefs),
        "reaction" => EffectStyle.Emoji(Field("symbol")),
        "image_overlay" => $"{spec.Config.GetProperty("opacity").GetInt32()}%",
        // No URL or user-provided text in activity titles or OS surfaces.
        _ => "",
    };
    public bool HasClock => Kind is not ("open_tab" or "sound") &&
        (Kind != "typing" || spec.Duration < host.Catalog.Interactions["typing"].Duration.Default);
    private double Remaining => Math.Min(spec.Duration - _elapsed.Elapsed.TotalSeconds,
        Local ? double.MaxValue : (double)_deadline - _receiver!.Gate.CurrentTime);
    public string Clock => TimeSpan.FromSeconds(Math.Clamp(Math.Ceiling(Remaining), 0, spec.Duration))
        .ToString(Remaining > 3599 ? @"h\:mm\:ss" : @"mm\:ss");
    private bool Authorized => !Closed && !host.Paused && !host.Exiting && (invitation == null ||
        (host.Client == _receiver && _receiver?.Gate.IsCurrent(invitation.Request.Id, invitation.Request.Generation) == true &&
         _receiver.Gate.CurrentTime < _deadline));
    public bool CanInteract => Authorized && Remaining > 0 && (Local || _elapsed.ElapsedMilliseconds >= 500);
    private string L(string en, string pl) => host.Prefs.L(en, pl);
    private string Field(string key) => spec.Config.GetProperty(key).GetString()!;
    public void Refresh(Invitation current) => _deadline = Math.Min(current.Request.Deadline, _deadline);

    public void Start()
    {
        if (!Authorized || !host.Catalog.Validate(spec)) { Cancel(); return; }
        _elapsed.Start();
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        if (Kind == "keyboard_mess") return;
        if (Kind is "sound" or "open_tab") { _ = RunOnce(); return; }
        try
        {
            Surface = new InteractionWindow(host, this, spec, invitation);
            if (!Authorized || !Surface.Present()) { Failed(); return; }
            Tick();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException or NotSupportedException)
        {
            Failed();
        }
    }

    private async Task RunOnce()
    {
        var success = false;
        try
        {
            if (Authorized && Kind == "sound")
                success = await ApprovedAudio.Play(Field("clip"), _stop.Token);
            else if (Kind == "open_tab" && WebDestination.TryParse(Field("url"), out var uri)
                && Authorized && Remaining > 0 && (Local || host.ReserveRemoteTab()))
                success = await host.Main.Launcher.LaunchUriAsync(uri!);
        }
        catch (Exception)
        {
            // OS errors may contain the URL. Never surface the exception or retry a handoff.
        }
        if (Closed) return;
        if (success && Authorized && Remaining > 0) Finish(new { });
        else Failed();
    }

    public void ShowHere()
    {
        if (Closed) return;
        if (Kind == "keyboard_mess" || Surface == null) host.Show("play");
        else Surface.ShowHere();
    }

    private void Tick()
    {
        if (Closed) return;
        if (!Authorized) { Cancel(); return; }
        if (Remaining > 0)
        {
            Surface?.Tick();
            return;
        }
        if (Kind is "message" or "overlay" or "image_overlay" or "reaction" or "countdown" or "focus" or "keyboard_mess")
            Finish(new { });
        else if (Surface?.Answer != null) Finish(Surface.Answer);
        else Cancel();
    }

    public void Respond(object result)
    {
        if (CanInteract) Finish(result);
    }

    private void Finish(object result)
    {
        if (!Authorized) { Cancel(); return; }
        Close();
        _ = Report(result);
    }

    private async Task Report(object result)
    {
        var completed = invitation == null || (_receiver != null && await _receiver.CompleteAsync(invitation.Request, result));
        if (host.Client != _receiver || host.Exiting) return;
        host.Receipt(this, Kind, completed ? ReceiptStatus.Completed : ReceiptStatus.Unconfirmed);
    }

    private void Failed()
    {
        if (Closed) return;
        Cancel();
        if (Local) host.Alert(Kind switch
        {
            "sound" => L("Audio is busy or unavailable.", "Odtwarzanie jest zajęte lub niedostępne."),
            "open_tab" => L("Couldn’t open the default browser.", "Nie udało się otworzyć domyślnej przeglądarki."),
            _ => L("This display can’t show the effect.", "Nie udało się wyświetlić efektu na tym ekranie."),
        });
    }

    public void Cancel()
    {
        if (Closed) return;
        Close();
        if (invitation != null && host.Client == _receiver) _receiver?.Dismiss(invitation.Request);
        host.Receipt(this, Kind, ReceiptStatus.Dismissed);
    }

    public void End()
    {
        if (Closed) return;
        Close();
        host.Receipt(this, Kind, ReceiptStatus.Stopped);
    }

    private void Close()
    {
        Closed = true;
        _timer.Stop();
        _stop.Cancel();
        _stop.Dispose();
        Surface?.Retire();
        Surface = null;
    }
}
