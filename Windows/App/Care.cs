using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;

namespace AbuCleaner.App;

public sealed record Manual(string Title, string Reason, string[] Steps, string? Address = null, string? Command = null)
{
    public static readonly Manual[] All =
    [
        new("Laufwerk prüfen", "Sichere vorher offene Dokumente.", ["Rechtsklick auf Laufwerk C:, dann „Eigenschaften“.", "Unter „Tools“ auf „Prüfen“ klicken."], "explorer:pc"),
        new("Windows-Dateien reparieren", "Braucht Administratorrechte, deshalb im Terminal.", ["Rechtsklick auf Start, dann „Terminal (Administrator)“.", "Befehl kopieren, einfügen und warten."], Command: "sfc /scannow"),
        new("Alte Windows-Version entfernen", "Danach gibt es keinen Weg zurück zur vorigen Version.", ["„Temporäre Dateien“ öffnen.", "„Vorherige Windows-Installation(en)“ ansehen.", "Nur löschen, wenn Windows rund läuft."], "ms-settings:storagesense"),
        new("Vorschläge von Windows", "Windows kann Papierkorb und Downloads selbst leeren. Sieh dir das vorher an.", ["„Speicheroptimierung“ öffnen und einzeln entscheiden."], "ms-settings:storagepolicies"),
    ];
}

public static class CareScreen
{
    private enum Stand { Running, Done, Failed }
    private static AppModel Model => AppModel.Shared;
    private static readonly State<IReadOnlyDictionary<string, (Stand Now, string Reason)>> Stands = new(new Dictionary<string, (Stand, string)>());

    public static Control Make()
    {
        _ = Model.LoadTrash();
        Control Section(int index, string title, Control rows) => Ui.V(10, Parts.SectionTitle(title), Ui.Card(rows)).Arrives(index);
        return Ui.V(0, Parts.Header("Wartung", "Kleine Hilfen, wenn etwas hakt"),
            Ui.Scroll(Ui.V(26,
                Section(1, "Platz schaffen", Ui.V(0, new Live(Trash), Ui.Divider(), Place("hourglass", "Temporäre Dateien", "Seit einer Woche unberührt", "Ansehen", () => { Model.Open(Page.Cleanup); if (Model.Cleanup.State.Peek == ScanState.Idle) Model.ScanCleanup(); }))),
                Section(2, "Probleme lösen", Ui.Rows(Maintenance.All, Task)),
                // Befehle zum Eintippen gehören nicht in den einfachen Modus.
                new Live(() => Section(3, "Anleitungen", Ui.Rows(Manual.All.Where(manual => !Model.Settings.SimpleMode.Value || manual.Command is null).ToList(), Guide)))).Pad(32, 8, 32, 32)).Fill());
    }

    private static Control Trash()
    {
        if (Model.Trash.Value is { } items)
            return Place("trash", "Papierkorb leeren", items.Count == 0 ? "Leer" : $"{items.Count.Counted("Objekt", "Objekte")} · {items.Sum(item => item.Bytes).Size()}", "Ansehen", Model.ReviewTrash, items.Count == 0 ? null : Risk.High, items.Count > 0);
        return Place("trash", "Papierkorb leeren", Model.TrashIsKnown.Value ? "Ließ sich nicht lesen, bitte im Explorer leeren" : "Wird gelesen …", "Im Explorer", () => SystemBridge.OpenTrash(Model.Places), isOn: Model.TrashIsKnown.Value);
    }

    private static Control Place(string symbol, string title, string text, string button, Action action, Risk? risk = null, bool isOn = true) =>
        Ui.H(14, new Icon(symbol, 18, Tone.Accent).Size(24), Ui.V(2, Ui.H(10, Ui.Medium(title), risk is { } some ? Parts.RiskBadge(some) : null).Left(), Ui.Soft(text, wraps: true)).Fill(), Buttons.Side(button, action, isOn).Says($"{title}: {button}")).Pad(16, 12);

    internal static string Symbol(MaintenanceTask task) => task.Id switch { "dns" => "globe", "thumbnails" => "photo", "store" => "bag", _ => "windowx" };
    private static Control Task(MaintenanceTask task) => new Live(() =>
    {
        (Stand Now, string Reason)? stand = Stands.Value.TryGetValue(task.Id, out var known) ? known : null; var isRunning = stand?.Now == Stand.Running;
        return Ui.H(14, new Icon(Symbol(task), 18, Tone.Accent).Size(24),
            Ui.V(2, Ui.Medium(task.Title), Ui.Soft(task.Purpose), stand?.Now == Stand.Failed ? Ui.Text($"Hat nicht geklappt: {stand.Value.Reason}", 12, Tone.Alert, wraps: true) : null).Fill(),
            stand?.Now == Stand.Done ? Ui.H(5, new Icon("check", 13, Tone.Accent, 2.6), Ui.Medium(Model.Places.IsDemo ? "Nur simuliert" : "Erledigt", 12, Tone.Accent)) : null, isRunning ? Ui.Busy() : null,
            Buttons.Side(task.Button, () => Model.Asks.Value = new($"{task.Title}?", task.Effect, task.Button, () => Run(task), false), !isRunning).Says($"{task.Title}: {task.Button}")).Pad(16, 12);
    });

    private static async void Run(MaintenanceTask task)
    {
        void Set(Stand now, string reason = "") => Stands.Value = new Dictionary<string, (Stand, string)>(Stands.Peek) { [task.Id] = (now, reason) };
        Set(Stand.Running); var isDemo = Model.Places.IsDemo;
        try { await System.Threading.Tasks.Task.Run(() => { if (!isDemo) task.Run(); }); Set(Stand.Done); }
        catch (Exception problem) { Set(Stand.Failed, problem.Message); }
    }

    private static Control Guide(Manual manual)
    {
        var isOpen = new State<bool>(false);
        Control Steps()
        {
            var list = new StackPanel { Spacing = 8, Children = { Ui.Soft(manual.Reason, wraps: true) } };
            for (var index = 0; index < manual.Steps.Length; index++) list.Children.Add(Ui.H(8, Ui.Soft($"{index + 1}.").Top(), Ui.Text(manual.Steps[index], 12, wraps: true).Fill()));
            if (manual.Command is { } command)
            {
                var copied = new State<bool>(false);
                list.Children.Add(new Border { CornerRadius = new(8), Padding = new(12, 8, 8, 8), Child = Ui.H(10, new SelectableTextBlock { Text = command, FontFamily = Ui.Mono, FontSize = 12, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }.Tint(TextBlock.ForegroundProperty, Tone.Ink).Fill(),
                    new Live(() => Buttons.Side(copied.Value ? "Kopiert" : "Kopieren", async () => { if (SystemBridge.Window?.Clipboard is { } board) { await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(board, command); copied.Value = true; } }))) }.Tint(Border.BackgroundProperty, Tone.Canvas));
            }
            if (manual.Address is { } address) list.Children.Add(Buttons.Side("Öffnen", () => { if (address == "explorer:pc") SystemBridge.OpenThisPc(); else SystemBridge.OpenSettings(address); }).Left());
            return list.Pad(16, 2, 16, 14);
        }
        return Ui.V(0, new Tap(new Border { Background = Avalonia.Media.Brushes.Transparent, Padding = new(16, 13), Child = Ui.H(10, Ui.Medium(manual.Title).Fill(), new OpenArrow(isOpen)) }, () => isOpen.Value = !isOpen.Peek, false).Says(manual.Title),
            new Live(() => isOpen.Value ? Steps() : null, () => isOpen.Value, new(0, -6)));
    }
}
