using System.Diagnostics;
using AbuCleaner.App;
using AbuCleaner.Core;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Page = AbuCleaner.App.Page;

namespace AbuCleaner.UiTests;

/// <summary>Bedient die App mit Maus und Tastatur und vergleicht danach, was wirklich auf der Platte liegt.</summary>
internal sealed class Clicks(MainWindow window, AppModel model, string root, Action<int> pump, Action<string> shot)
{
    private int passed, failed;
    private readonly string home = Path.Combine(root, "Home");

    private void Check(string what, bool isRight) { if (isRight) passed++; else { failed++; Console.WriteLine($"FALSCH: {what}"); shot($"falsch-{failed}"); } }
    private void Wait(string what, Func<bool> done) { var watch = Stopwatch.StartNew(); while (!done() && watch.Elapsed.TotalSeconds < 20) pump(1); pump(6); Check(what, done()); }

    /// <summary>Alle Dateien außerhalb der eigenen Ablage der App.</summary>
    private HashSet<string> Files() => Directory.EnumerateFiles(home, "*", SearchOption.AllDirectories).Where(path => !path.Contains("/Abu Cleaner/")).Select(path => Path.GetRelativePath(home, path)).ToHashSet();
    private int Binned() => Directory.EnumerateFileSystemEntries(Path.Combine(root, "Papierkorb"), "$R*").Count();

    private static string Name(Control control) => AutomationProperties.GetName(control) ?? "";
    private static bool Says(Control control, string text) => Name(control) == text || Name(control).StartsWith(text + ",", StringComparison.Ordinal) || Name(control).StartsWith(text + " auswählen", StringComparison.Ordinal)
        || control.GetVisualDescendants().OfType<TextBlock>().Any(block => block.Text == text && block.IsEffectivelyVisible);
    private Button? Find(string text, bool isPill) => window.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible && (!isPill || button is Pill) && Says(button, text)).LastOrDefault();

    /// <summary>Klickt nur, wenn der Knopf an dieser Stelle auch wirklich obenauf liegt.</summary>
    private bool Click(string text, bool isPill = true, int at = -1)
    {
        var button = at < 0 ? Find(text, isPill) : window.GetVisualDescendants().OfType<Button>().Where(one => one.IsEffectivelyVisible && Says(one, text)).ElementAtOrDefault(at);
        if (button is null) { Check($"„{text}“ ist da", false); return false; }
        button.BringIntoView(); pump(3);
        var point = button.TranslatePoint(new(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        if (window.InputHitTest(point) is not Visual hit || hit != button && !hit.GetVisualAncestors().Contains(button)) { Check($"„{text}“ ist erreichbar", false); return false; }
        window.MouseMove(point); window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left); pump(8);
        return true;
    }
    private void Press(Key key, RawInputModifiers with = RawInputModifiers.None) { window.KeyPress(key, with, PhysicalKey.None, null); window.KeyRelease(key, with, PhysicalKey.None, null); pump(8); }

    public int Run()
    {
        // Erster Start: Rundgang vor und zurück, dann in die App
        Click("Rundgang starten"); Check("Rundgang beginnt", model.Settings.IntroStep.Peek == 1);
        Click("Weiter"); Click("Zurück"); Check("Zurück geht", model.Settings.IntroStep.Peek == 1);
        for (var step = 1; step < TourStop.Last; step++) Click("Weiter");
        Check("Wünsche am Ende", model.Settings.IntroStep.Peek == TourStop.Last);
        Click("Nur öffnen"); Check("Einführung ist vorbei", model.Settings.IntroDone.Peek);

        // Tasten
        foreach (var page in Enum.GetValues<Page>()) { Press(Key.D1 + (int)page, RawInputModifiers.Control); Check($"Strg+{(int)page + 1}", model.Page.Peek == page); }
        Press(Key.OemComma, RawInputModifiers.Control); Check("Strg+Komma", model.ShowsSettings.Peek); Click("Dunkel", false); Check("Dunkel gewählt", model.Settings.Look.Peek == Look.Dark); Click("Hell", false);
        Press(Key.Escape); Check("Escape schließt die Einstellungen", !model.ShowsSettings.Peek);
        foreach (var page in new[] { "Speicher", "Doppeltes", "Programme", "Wartung", "Verlauf", "Übersicht" }) { Click(page, false, 0); Check($"Seitenleiste: {page}", model.Page.Peek.Title() == page); }

        // Untersuchen und schnell bereinigen
        var start = Files();
        Click("PC untersuchen"); Wait("Untersuchung", () => model.LastAnalysis.Peek is not null && !model.IsAnalyzing.Peek); Check("Untersuchen ändert nichts", Files().SetEquals(start));
        Click("Schnell bereinigen"); Wait("Suche", () => model.Guide.Now.Peek == GuidedRun.Step.Search && model.Guide.Scan.State.Peek == ScanState.Done);
        Check("Suchen ändert nichts", Files().SetEquals(start));
        var chosen = model.Guide.Chosen.Select(item => Path.GetRelativePath(home, item.Path)).ToList(); var bin = Binned();
        Click("Bereinigen"); Wait("Aufräumen", () => model.Guide.Now.Peek == GuidedRun.Step.Done);
        var gone = start.Except(Files()).ToList();
        Check($"Nur Angezeigtes ist weg ({gone.Count})", gone.Count > 0 && gone.All(path => chosen.Any(item => path == item || path.StartsWith(item + "/", StringComparison.Ordinal))));
        Check("Alles liegt im Papierkorb", Binned() == bin + chosen.Count);
        Click("Zurückholen"); Wait("Zurückgeholt", () => Files().SetEquals(start) && model.Guide.Now.Peek == GuidedRun.Step.Choose);

        // Große Datei: erst abbrechen, dann wirklich
        model.Open(Page.Storage); pump(8); Click("Messen"); Wait("Speicher gemessen", () => model.Storage.State.Peek == ScanState.Done);
        Click("Große Dateien", false);
        var row = window.GetVisualDescendants().OfType<Check>().First(check => check.IsEffectivelyVisible && Name(check).Contains("Archiv")); row.BringIntoView(); pump(2);
        var spot = row.TranslatePoint(new(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value; window.MouseDown(spot, MouseButton.Left); window.MouseUp(spot, MouseButton.Left); pump(8);
        Click("Entfernen …"); Check("Rückfrage erscheint", model.Flow.Peek is Flow.Review); Press(Key.Enter); Check("Eingabetaste löscht nicht", model.Flow.Peek is Flow.Review && Files().SetEquals(start));
        Click("Abbrechen"); Check("Abbrechen lässt alles", model.Flow.Peek is Flow.None && Files().SetEquals(start));
        Click("Entfernen …"); Press(Key.Escape); Check("Escape lässt alles", model.Flow.Peek is Flow.None && Files().SetEquals(start));
        Click("Entfernen …"); Click("In den Papierkorb"); Wait("Entfernt", () => model.Flow.Peek is Flow.Finished);
        Check("Genau diese Datei ist weg", start.Except(Files()).SequenceEqual([Path.Combine("Documents", "Archiv alter Rechner.zip")]));
        Click("Rückgängig"); Wait("Rückgängig", () => Files().SetEquals(start));

        // Doppeltes: ein Exemplar bleibt immer
        model.Open(Page.Duplicates); pump(8); Click("Suchen"); Wait("Doppeltes", () => model.Duplicates.State.Peek == ScanState.Done);
        var groups = model.Duplicates.Value.Peek!.Groups; Click("Kopien auswählen"); var picked = model.DuplicateSelection.Peek.Count;
        Check("Kopien gewählt", picked > 0 && groups.All(group => group.Files.Any(file => !model.DuplicateSelection.Has(file.Path))));
        Click("Entfernen …"); Click("In den Papierkorb"); Wait("Kopien entfernt", () => model.Flow.Peek is Flow.Finished); Click("Fertig");
        Check("Je ein Exemplar ist noch da", groups.All(group => group.Files.Any(file => File.Exists(file.Path))) && start.Except(Files()).Count() == picked);
        model.Open(Page.History); pump(8); Click("Alle zurückholen"); Wait("Verlauf holt zurück", () => Files().SetEquals(start));

        // Programm: Persönliches bleibt, wenn man es nicht selbst anhakt
        model.Open(Page.Apps); pump(8);
        Wait("Programme", () => model.Apps.Peek.Count > 0 && !model.IsLoadingApps.Peek); Click("Skizzenbuch", false); Wait("Reste", () => model.Leftovers.State.Peek == ScanState.Done);
        Click("Deinstallieren …"); Click("Abbrechen"); Check("Programm noch da", File.Exists(Path.Combine(root, "Programme/Skizzenbuch/Skizzenbuch.exe")));
        Click("Deinstallieren …"); Click("Deinstallieren"); Wait("Deinstalliert", () => model.Flow.Peek is Flow.Finished); Click("Fertig");
        Check("Programm ist weg", !File.Exists(Path.Combine(root, "Programme/Skizzenbuch/Skizzenbuch.exe")) && model.Apps.Peek.All(app => app.Name != "Skizzenbuch"));
        Check("Zeichnungen bleiben", Files().Contains(Path.Combine("AppData", "Roaming", "Skizzenbuch", "zeichnungen.db")));

        // Papierkorb: ohne Haken geht nichts
        model.Open(Page.Care); pump(8); var rest = Files(); var full = Binned(); Click("Ansehen", true, 0); Wait("Papierkorb", () => model.Flow.Peek is Flow.Trash);
        Check("Ohne Haken gesperrt", Find("Endgültig löschen", true) is { IsEffectivelyEnabled: false }); Press(Key.Enter); Check("Eingabetaste leert nicht", Binned() == full);
        Click("Ich brauche nichts davon mehr", false); Click("Endgültig löschen"); Wait("Geleert", () => model.Flow.Peek is Flow.Emptied); Click("Fertig");
        Check("Papierkorb leer, Dateien unberührt", full > 0 && Binned() == 0 && Files().SetEquals(rest));

        Console.WriteLine($"Klicks: {passed} richtig, {failed} falsch");
        return failed;
    }
}
