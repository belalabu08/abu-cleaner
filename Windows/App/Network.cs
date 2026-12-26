using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AbuCleaner.App;

public abstract record NetworkState
{
    public sealed record Idle : NetworkState;
    /// <summary>Im Hotspot fragt der Test zuerst, weil er viel Datenvolumen verbraucht.</summary>
    public sealed record Asking : NetworkState;
    public sealed record Running : NetworkState;
    public sealed record Done(NetworkReport Report) : NetworkState;
    public sealed record Failed(NetworkFailure Failure) : NetworkState;
}

/// <summary>Netzwerktest für das Fenster neben der Uhr. Läuft nur auf Klick, nie von allein.</summary>
public sealed class NetworkModel(bool isDemo)
{
    public readonly State<NetworkState> Now = new(new NetworkState.Idle());
    public bool IsRunning => Now.Peek is NetworkState.Running;
    public NetworkTest Test = new();
    /// <summary>Demo ohne Internet: „--netz schwach“, „mittel“, „gut“, „mobil“, „hotspot“, „offline“, „server“, „voll“ oder „fehler“. „echt“ misst wirklich.</summary>
    public string Wish = Places.Argument(Environment.GetCommandLineArgs(), "--netz") ?? "";
    /// <summary>Wie lange die Demo so tut, als ob sie misst.</summary>
    public TimeSpan Rehearsal = TimeSpan.FromSeconds(3);
    private CancellationTokenSource? stop;

    public async void Start(bool evenIfCostly = false)
    {
        if (IsRunning) return;
        var mine = stop = new CancellationTokenSource(); Now.Value = new NetworkState.Running();
        NetworkState result;
        try { result = isDemo && Wish != "echt" ? await Rehearse(evenIfCostly, mine.Token) : await Task.Run(() => Measure(evenIfCostly, mine.Token)); }
        catch (OperationCanceledException) { result = new NetworkState.Idle(); }
        catch (Exception error) { result = new NetworkState.Failed((error as NetworkProblem)?.Failure ?? NetworkFailure.Failed); }
        // Ein abgebrochener Lauf darf den nächsten nicht überschreiben.
        if (stop == mine) { stop = null; Now.Value = result; }
    }

    private async Task<NetworkState> Measure(bool evenIfCostly, CancellationToken cancel)
    {
        if (!Test.IsOnline()) return new NetworkState.Failed(NetworkFailure.Offline);
        if (!evenIfCostly && NetworkFacts.IsCostly()) return new NetworkState.Asking();
        // Reißt die Verbindung mittendrin ab, endet der Test sofort und zeigt keine halben Werte.
        using var both = CancellationTokenSource.CreateLinkedTokenSource(cancel); var test = Test.Run(both.Token);
        while (await Task.WhenAny(test, Task.Delay(700, cancel)) != test)
            if (!Test.IsOnline()) { both.Cancel(); try { await test; } catch (Exception) { } cancel.ThrowIfCancellationRequested(); return new NetworkState.Failed(NetworkFailure.Offline); }
        return new NetworkState.Done(await test);
    }

    public void Cancel() { var old = stop; stop = null; old?.Cancel(); if (IsRunning) Now.Value = new NetworkState.Idle(); }
    /// <summary>Beim nächsten Öffnen kann das Netz ein anderes sein. Ein laufender Test endet zuerst.</summary>
    public void Forget() { if (!IsRunning) Now.Value = new NetworkState.Idle(); }

    /// <summary>Letztes Ergebnis für die Kachel.</summary>
    public string? Summary => Now.Value switch
    {
        NetworkState.Running => "Läuft …",
        NetworkState.Done { Report: var report } => $"{report.Grade.Title()}, {report.Down.Megabits()} Mbit/s",
        NetworkState.Failed { Failure: NetworkFailure.Offline } => "Keine Verbindung",
        NetworkState.Failed { Failure: NetworkFailure.Unreachable } => "Kein Internet",
        NetworkState.Failed { Failure: NetworkFailure.Busy } => "Später noch mal",
        NetworkState.Failed => "Fehlgeschlagen",
        _ => null,
    };

    private async Task<NetworkState> Rehearse(bool evenIfCostly, CancellationToken cancel)
    {
        NetworkState result = Wish switch
        {
            "schwach" => new NetworkState.Done(new(3.1e6, .8e6, 96, -83, NetworkLink.Wireless)),
            "mittel" => new NetworkState.Done(new(180e6, 2.4e6, 31, -58, NetworkLink.Wireless)),
            "gut" => new NetworkState.Done(new(61e6, 12e6, 24)),
            "mobil" => new NetworkState.Done(new(44e6, 9e6, 41, null, NetworkLink.Mobile)),
            "hotspot" when !evenIfCostly => new NetworkState.Asking(),
            "offline" => new NetworkState.Failed(NetworkFailure.Offline),
            "server" => new NetworkState.Failed(NetworkFailure.Unreachable),
            "voll" => new NetworkState.Failed(NetworkFailure.Busy),
            "fehler" => new NetworkState.Failed(NetworkFailure.Failed),
            _ => new NetworkState.Done(new(314e6, 88e6, 18, -52, NetworkLink.Wireless)),
        };
        await Task.Delay(result is NetworkState.Asking or NetworkState.Failed { Failure: NetworkFailure.Offline } ? TimeSpan.FromSeconds(.1) : Rehearsal, cancel);
        return result;
    }
}

internal static class NetworkWords
{
    public static string Title(this NetworkGrade grade) => grade switch { NetworkGrade.Weak => "Schwach", NetworkGrade.Fair => "Mittel", NetworkGrade.Good => "Gut", _ => "Sehr gut" };
    /// <summary>Wofür es reicht, oder was bremst.</summary>
    public static string Advice(this NetworkReport report) =>
        report.Grade <= NetworkGrade.Fair && report.SignalGrade <= NetworkGrade.Fair ? "Näher am Router wird es besser" : report.IsHeldBackByUpload ? "Der Upload bremst"
        : report.Grade switch { NetworkGrade.Weak => "Reicht zum Surfen", NetworkGrade.Fair => "Reicht für HD-Videos", NetworkGrade.Good => "Reicht für 4K-Videos", _ => "Reicht für alles" };
    /// <summary>Bit pro Sekunde, wie Internetanbieter sie angeben.</summary>
    public static string Megabits(this double bits) => (bits / 1e6).ToString(bits < 9.95e6 ? "0.0" : "#,0", Format.German);
}

/// <summary>Netzwerktest im Fenster neben der Uhr: oben das Urteil, darunter die Messwerte.</summary>
internal sealed class NetworkPanel : Decorator
{
    private static NetworkModel Network => AppModel.Shared.Network;

    public NetworkPanel(Action back) => Child = Ui.V(14, TrayPanel.Header("Netzwerktest", back),
        Ui.H(18, new Live(() => Emblem(Network.Now.Value), () => Network.Now.Value).Size(104, 104),
            new Live(() => Ui.V(10, Outcome(Network.Now.Value), Action(Network.Now.Value)).Middle(), () => Network.Now.Value, new(0, 8)).Fill()).Size(height: 118),
        new Live(() => Network.Now.Value is NetworkState.Running or NetworkState.Done ? Values(Network.Now.Value) : null),
        Ui.Soft("Lädt kurz Testdaten von Apple oder Cloudflare.", 11));

    private static Pill Action(NetworkState state) => state switch
    {
        NetworkState.Running => Buttons.Side("Abbrechen", Network.Cancel),
        NetworkState.Asking => Buttons.Main("Trotzdem testen", () => Network.Start(true)),
        NetworkState.Idle => Buttons.Main("Testen", () => Network.Start()),
        _ => Buttons.Main("Neu testen", () => Network.Start()),
    };

    private static Control Emblem(NetworkState state)
    {
        if (state is NetworkState.Running) return Ui.Z(new Sparks(false, 90) { Width = 150, Height = 150, Margin = new(-23) }, new CoreMark(Mood.Searching, 82, false));
        var plate = new Border { CornerRadius = new(52), Background = new SolidColorBrush(Tone.Hex(0xFFFFFF, .06)) };
        if (state is NetworkState.Done { Report.Grade: var grade }) return Ui.Z(plate, grade >= NetworkGrade.Good ? new Sparks(true, 104) { Width = 180, Height = 180, Margin = new(-38) } : null, new StrengthBars(grade).Size(52, 44).Center().Middle());
        var symbol = state switch { NetworkState.Asking => "hotspot", NetworkState.Failed { Failure: NetworkFailure.Offline } => "offline", NetworkState.Failed { Failure: NetworkFailure.Unreachable } => "wifialert", NetworkState.Failed => "warning", _ => "wifi" };
        return Ui.Z(plate, new Icon(symbol, 38, state is NetworkState.Failed ? Tone.Alert : Tone.Accent, 1.3).Center().Middle());
    }

    private static Control Outcome(NetworkState state)
    {
        static Control Line(string title, string text) => Ui.V(2, Ui.Bold(title, 14), Ui.Soft(text));
        return state switch
        {
            NetworkState.Running => Line("Test läuft …", "Dauert etwa 10 Sekunden"),
            NetworkState.Asking => Line("Datenvolumen sparen?", "Der Test braucht viel davon"),
            NetworkState.Done { Report: var report } => Ui.V(2, Ui.Display(report.Grade.Title(), 19), Ui.Soft(report.Advice())),
            NetworkState.Failed { Failure: NetworkFailure.Offline } => Line("Keine Verbindung", "WLAN oder Kabel prüfen"),
            NetworkState.Failed { Failure: NetworkFailure.Unreachable } => Line("Kein Internet", "Testserver antwortet nicht"),
            NetworkState.Failed { Failure: NetworkFailure.Busy } => Line("Testserver ausgelastet", "Versuch es später noch mal"),
            NetworkState.Failed => Line("Test fehlgeschlagen", "Versuch es noch mal"),
            _ => Line("Bereit", "Dauert etwa 10 Sekunden"),
        };
    }

    /// <summary>Während des Tests steht hier, was gerade wirklich übertragen wird, danach das Ergebnis.</summary>
    private static Control Values(NetworkState state)
    {
        var report = (state as NetworkState.Done)?.Report; var live = report is null ? AppModel.Shared.Monitor.Network.Value : null;
        return TrayPanel.Strip(
            TrayPanel.Reading("arrowdown", "Download", (report?.Down ?? live?.Down * 8)?.Megabits(), unit: "Mbit/s"),
            TrayPanel.Reading("arrowup", "Upload", (report?.Up ?? live?.Up * 8)?.Megabits(), unit: "Mbit/s"),
            TrayPanel.Reading("clock", "Antwort", report?.Delay is { } delay ? $"{Math.Max(1, Math.Round(delay))}" : null, "Zeit bis zum Testserver und zurück. Steht er weit weg, ist sie höher.", "ms"),
            report?.Link switch
            {
                NetworkLink.Cable => TrayPanel.Reading("cable", "Anschluss", "Kabel", unit: " "),
                NetworkLink.Mobile => TrayPanel.Reading("hotspot", "Anschluss", "Mobilfunk", unit: " "),
                _ => TrayPanel.Reading("wifi", "WLAN", report?.SignalGrade is { } grade ? grade == NetworkGrade.Strong ? "Stark" : grade.Title() : null, report?.Signal is { } signal ? $"Empfang {signal} dBm" : "Empfang", "Signal"),
            });
    }
}

/// <summary>Vier Balken, wie beim Handyempfang.</summary>
internal sealed class StrengthBars(NetworkGrade grade) : Control
{
    private double grown = Motion.IsStill ? 1 : 0;
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); if (Motion.IsReduced) { grown = 1; return; } Motion.Run(this, .7, x => { grown = x; InvalidateVisual(); }); }
    public override void Render(DrawingContext context)
    {
        const double gap = 5; var width = (Bounds.Width - 3 * gap) / 4;
        IBrush lit = grade switch { NetworkGrade.Weak => new SolidColorBrush(Tone.Of(Tone.Alert, true)), NetworkGrade.Fair => new SolidColorBrush(Tone.Of(Tone.Caution, true)), _ => Tone.Orbit };
        for (var step = 1; step <= 4; step++)
        {
            var isLit = step <= (int)grade; var height = Bounds.Height * (isLit ? .12 + (.13 + .25 * (step - 1)) * Motion.Springy(Math.Clamp(grown * 1.4 - step * .1, 0, 1)) : .25 + .25 * (step - 1));
            context.DrawRectangle(isLit ? lit : new SolidColorBrush(Tone.Hex(0xFFFFFF, .16)), null, new Rect((step - 1) * (width + gap), Bounds.Height - height, width, height), 3.5, 3.5);
        }
    }
}
