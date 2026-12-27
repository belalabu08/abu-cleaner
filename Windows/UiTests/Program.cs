// Zeichnet jede Ansicht mit Beispieldaten in Bilder, ganz ohne Bildschirm.
// Aufruf: „Abu Cleaner Bilder“ <Zielordner> --demo <Beispielordner> --teil seiten|weitere|rest|klicks|sprache [--sprache de]
//     oder: „Abu Cleaner Bilder“ --symbole <Zielordner>
using System.Diagnostics;
using AbuCleaner.App;
using AbuCleaner.Core;
using AbuCleaner.UiTests;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Page = AbuCleaner.App.Page;

// Bilder für Programm und Installer, aus demselben Zeichen wie die Oberfläche
if (args[0] == "--symbole")
{
    Directory.CreateDirectory(args[1]);
    File.WriteAllBytes(Path.Combine(args[1], "AbuCleaner.ico"), LightCore.IconFile(LightCore.Tile, 16, 20, 24, 32, 40, 48, 64, 128, 256));
    File.WriteAllBytes(Path.Combine(args[1], "Seite.bmp"), Artwork.Side(328, 628));
    return 0;
}

var target = Path.GetFullPath(args[0]); Directory.CreateDirectory(target);
var part = Places.Argument(args, "--teil");
var root = Places.Argument(args, "--demo")!;

Motion.IsStill = true; LightField.Insists = part is not ("klicks" or "sprache");
AppBuilder.Configure<Application>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
var model = AbuCleaner.App.Program.Prepare(Application.Current!, ["--demo", root, "--sprache", Places.Argument(args, "--sprache") ?? "en", "--frei", "34", .. part == "klicks" ? new[] { "--einfuehrung" } : []]);
Console.WriteLine($"Lichtraum: {LightShader.Problem ?? "in Ordnung"}");
var window = new MainWindow(); SystemBridge.Window = window; window.Show();
var problems = 0; var clock = Stopwatch.StartNew();

void Pump(int rounds = 6) { for (var index = 0; index < rounds; index++) { Dispatcher.UIThread.RunJobs(); if (part == "klicks") AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(3); } }
void Until(Func<bool> done, string what) { var wait = Stopwatch.StartNew(); while (!done()) { Pump(1); if (wait.Elapsed.TotalSeconds > 25) { Console.WriteLine($"FEHLT: {what}"); problems++; return; } } Pump(); }
void Shot(string name, Window? of = null)
{
    for (var index = 0; index < 3; index++) { Pump(3); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    using var picture = (of ?? window).CaptureRenderedFrame();
    if (picture is null) { Console.WriteLine($"KEIN BILD: {name}"); problems++; return; }
    picture.Save(Path.Combine(target, name + ".png"), new PngBitmapEncoderOptions());
}
void Go(Page page) { model.Open(page); Pump(); }
void Dark(bool on) { model.Settings.Look.Value = on ? Look.Dark : Look.Light; Pump(); }

void Photos() { model.DuplicateTab.Value = DuplicateTab.Photos; model.ScanPhotos(); Until(() => model.Photos.State.Peek == ScanState.Done, "Fotos"); Pump(40); }
void Measure() { Go(Page.Storage); if (model.Storage.State.Peek == ScanState.Idle) model.ScanStorage(model.Places.Home); Until(() => model.Storage.State.Peek == ScanState.Done, "Speicher"); Pump(20); }

Dark(false);
if (part == "klicks") problems += new Clicks(window, model, root, Pump, name => Shot("6-" + name)).Run();
if (part == "seiten")
{
Shot("01-uebersicht-start");
model.Analyze(); Until(() => model.LastAnalysis.Peek is not null && !model.IsAnalyzing.Peek, "Untersuchung"); Shot("02-uebersicht");
Dark(true); Shot("03-uebersicht-dunkel"); Dark(false);
Go(Page.Guide); Shot("04-bereinigen");
model.Guide.Start(CleanMode.Quick); Until(() => model.Guide.Scan.State.Peek == ScanState.Done, "Geführte Suche"); Shot("05-ansehen");
Dark(true); Shot("06-ansehen-dunkel"); Dark(false);
Go(Page.Cleanup); Until(() => model.Cleanup.State.Peek == ScanState.Done, "Einzelsuche"); Shot("07-einzeln");
Measure(); Shot("08-ordner");
Dark(true); Shot("09-ordner-dunkel"); Dark(false);
model.FolderPath.Value = [model.Storage.Value.Peek!.Root.Children.OrderByDescending(child => child.Bytes).First(child => !child.IsPackage).Path]; Pump(30); Shot("10-ordner-innen"); model.FolderPath.Value = [];
model.StorageTab.Value = StorageTab.Kinds; Pump(); Shot("11-typen");
model.StorageTab.Value = StorageTab.Large; Pump(); Shot("12-gross");
Go(Page.Duplicates); Shot("13-doppeltes-start");
model.DuplicateMinimum.Value = 100 << 10; model.ScanDuplicates(); Until(() => model.Duplicates.State.Peek == ScanState.Done, "Doppeltes");
if (model.Duplicates.Value.Peek!.Groups is [var first, ..]) model.DuplicateSelection.Replace(first.Files.Where(file => file.Path != first.Keeper).Select(file => file.Path));
Pump(); Shot("14-doppeltes");
}
if (part == "weitere")
{
Go(Page.Duplicates); Photos(); Shot("15-fotos");
Go(Page.Apps); Until(() => model.Apps.Peek.Count > 0 && !model.IsLoadingApps.Peek, "Programme"); Shot("16-programme");
model.Select(model.Apps.Peek.First(app => app.Name == "Doodle Desk")); Until(() => model.Leftovers.State.Peek == ScanState.Done, "Reste"); Shot("17-programm");
model.AppsTab.Value = AppsTab.Startup; Until(() => model.Startup.Peek is not null, "Autostart"); Shot("18-autostart");
Go(Page.Care); Pump(10); Shot("19-wartung");
model.HistoryTab.Value = HistoryTab.Space; Go(Page.History); Shot("20-verlauf-platz"); model.HistoryTab.Value = HistoryTab.Cleaned; Shot("21-verlauf");

// Blätter und Rückfragen
Measure(); model.StorageTab.Value = StorageTab.Large;
var large = model.Storage.Value.Peek!.LargeFiles.Take(3).ToList();
model.Review(new(L("Remove these files?", "Diese Dateien entfernen?"), large.Select(file => Files.Removal(file)).ToList(), Files.CloudHint(large))); Pump(); Shot("22-entfernen"); model.CloseFlow();
model.ReviewTrash(); Until(() => model.Flow.Peek is Flow.Trash, "Papierkorb"); Shot("23-papierkorb"); model.CloseFlow(); Pump();
model.ShowsSettings.Value = true; Shot("24-einstellungen"); Dark(true); Shot("25-einstellungen-dunkel"); Dark(false); model.ShowsSettings.Value = false;
model.Inspect([model.Places.Downloads]); Pump(20); Shot("26-ordner-geoeffnet"); model.Inspected.Value = [];
model.Asks.Value = new(L("Permanently delete what’s in the Recycle Bin?", "Papierkorb-Inhalt endgültig löschen?"), L("3 items · 1.2 GB. This can’t be undone.", "3 Objekte · 1,2 GB. Das lässt sich nicht rückgängig machen."), L("Delete permanently", "Endgültig löschen"), () => { }); Shot("27-rueckfrage"); model.Asks.Value = null;
if (large.Count > 0) { model.Preview.Value = model.Photos.Value.Peek?.Groups.FirstOrDefault()?.Photos[0].Path ?? large[0].Path; Pump(40); Shot("28-vorschau"); model.Preview.Value = null; }

}
if (part == "rest")
{
// Aufräumen im Beispielordner, mit dessen eigenem Papierkorb
Go(Page.Guide); if (model.Guide.Scan.State.Peek != ScanState.Done) { model.Guide.Start(CleanMode.Quick); Until(() => model.Guide.Scan.State.Peek == ScanState.Done, "Suche"); }
var before = model.Guide.Chosen.Count; model.Guide.Confirm(); Until(() => model.Guide.Now.Peek == GuidedRun.Step.Done, "Aufräumen"); Shot("29-ergebnis");
if (before == 0 || model.Guide.Report.Removal.Removed.Count != before || model.Guide.Restorable.Count != before) { Console.WriteLine($"FALSCH: {before} gewählt, {model.Guide.Report.Removal.Removed.Count} entfernt"); problems++; }
Go(Page.History); Shot("29-verlauf"); Go(Page.Overview); Shot("29-uebersicht");
Go(Page.Guide); model.Guide.Undo(); Until(() => model.Guide.Restorable.Count == 0 && model.Entries.Peek.All(entry => entry.RestoredAt is not null), "Zurückholen"); Go(Page.History); Shot("29-zurueckgeholt");

// Einführung
model.Settings.IntroDone.Value = false; model.Settings.IntroStep.Value = 0; Pump(10); Shot("30-einfuehrung");
for (var step = 1; step <= TourStop.All.Length; step++) { model.Settings.IntroStep.Value = step; Pump(10); Shot($"3{step}-rundgang"); }
model.Settings.IntroStep.Value = TourStop.Last; Pump(10); Shot("37-wuensche"); Dark(true); Shot("38-wuensche-dunkel"); Dark(false);
model.Settings.IntroDone.Value = true;

model.Analyze(); Until(() => model.LastAnalysis.Peek is not null && !model.IsAnalyzing.Peek, "Untersuchung"); Measure(); Go(Page.Duplicates); Photos();
// Kleines Fenster und einfacher Modus
window.Width = 1000; window.Height = 660; model.StorageTab.Value = StorageTab.Folders;
foreach (var (page, name) in new[] { (Page.Overview, "uebersicht"), (Page.Storage, "speicher"), (Page.Guide, "bereinigen"), (Page.Duplicates, "fotos") }) { Go(page); Pump(20); Shot($"40-klein-{name}"); }
model.Settings.SimpleMode.Value = true; Go(Page.Guide); Shot("41-einfach");

// Kleines Fenster neben der Uhr
var tray = new TrayPanel((_, _) => { }, () => { }); tray.Toggle(new(600, 700)); Pump(20); Shot("50-infobereich", tray);

// Netzwerktest: jeder Zustand, bedient mit echten Klicks
void Right(string what, bool isRight) { if (isRight) return; Console.WriteLine($"FALSCH: {what}"); problems++; Shot($"5x-falsch-{problems}", tray); }
bool Tap(string text)
{
    var button = tray.GetVisualDescendants().OfType<Button>().LastOrDefault(one => one.IsEffectivelyVisible && (AutomationProperties.GetName(one) ?? "").Split(',')[0] == text);
    if (button?.TranslatePoint(new(button.Bounds.Width / 2, button.Bounds.Height / 2), tray) is not { } at) { Right($"„{text}“ ist da", false); return false; }
    tray.MouseMove(at); tray.MouseDown(at, MouseButton.Left); tray.MouseUp(at, MouseButton.Left); Pump(10); return true;
}
bool Shows(string text) => tray.GetVisualDescendants().OfType<TextBlock>().Any(block => block.IsEffectivelyVisible && block.Text == text);
var net = model.Network; net.Rehearsal = TimeSpan.FromSeconds(.4);
net.Wish = ""; Tap(L("Network test", "Netzwerktest")); Right("Test läuft sofort", net.IsRunning && Shows(L("Testing…", "Test läuft …"))); Shot("51-netz-laeuft", tray);
Tap(L("Cancel", "Abbrechen")); Right("Abbrechen", net.Now.Peek is NetworkState.Idle && Shows(L("Ready", "Bereit"))); Pump(200); Right("Abgebrochenes meldet sich nicht mehr", net.Now.Peek is NetworkState.Idle); Shot("52-netz-bereit", tray);
Tap(L("Start test", "Testen")); tray.Toggle(default); Pump(5); Right("Läuft geschlossen weiter", !tray.IsVisible && net.IsRunning); Until(() => !net.IsRunning, "Test im Hintergrund"); Thread.Sleep(400);
tray.Toggle(new(600, 700)); Pump(20); Right("Ergebnis beim nächsten Öffnen", Shows(L("Excellent", "Sehr gut")) && Shows("314") && Shows("88") && Shows(L("Strong", "Stark"))); Shot("53-netz-sehr-gut", tray);
Tap(L("Back", "Zurück")); Right("Ergebnis auf der Kachel", Shows(L("Excellent, 314 Mbit/s", "Sehr gut, 314 Mbit/s"))); Shot("54-kachel", tray); Tap(L("Network test", "Netzwerktest")); Right("Ergebnis wird gezeigt statt neu gemessen", !net.IsRunning && Shows(L("Excellent", "Sehr gut")));
foreach (var (wish, title, text) in new[] { ("gut", L("Good", "Gut"), L("Cable", "Kabel")), ("mittel", L("Fair", "Mittel"), L("Upload is holding you back", "Der Upload bremst")), ("schwach", L("Weak", "Schwach"), L("Move closer to your router", "Näher am Router wird es besser")), ("mobil", L("Good", "Gut"), L("Mobile", "Mobilfunk")), ("hotspot", L("On limited data?", "Datenvolumen sparen?"), L("This test uses a lot of it", "Der Test braucht viel davon")), ("offline", L("Not connected", "Keine Verbindung"), L("Check your Wi-Fi or cable", "WLAN oder Kabel prüfen")), ("server", L("No internet", "Kein Internet"), L("Test server isn’t responding", "Testserver antwortet nicht")), ("voll", L("Test server is busy", "Testserver ausgelastet"), L("Please try again later", "Versuch es später noch mal")), ("fehler", L("Test failed", "Test fehlgeschlagen"), L("Please try again", "Versuch es noch mal")) })
{
    net.Wish = wish; Tap(L("Test again", "Neu testen")); Until(() => !net.IsRunning, wish); Pump(10); Right($"{wish}: {title}", Shows(title) && Shows(text)); Shot($"55-netz-{wish}", tray);
    if (wish == "hotspot") { Tap(L("Test anyway", "Trotzdem testen")); Right("Trotzdem testen", net.IsRunning); Until(() => !net.IsRunning, "Hotspot"); Pump(10); Right("Ergebnis im Hotspot", Shows(L("Excellent", "Sehr gut"))); }
}
tray.Toggle(default); Pump(5); Thread.Sleep(400); tray.Toggle(new(600, 700)); Pump(20); Right("Nach dem Schließen frisch", net.Now.Peek is NetworkState.Idle && Shows(L("Free up RAM", "RAM bereinigen"))); Tap(L("Quit apps", "Apps beenden")); Right("Apps beenden geht weiter", Shows(L("Apps in RAM", "Apps im RAM"))); Tap(L("Back", "Zurück")); Right("Zurück geht weiter", Shows(L("Recycle Bin", "Papierkorb")));
}

if (part == "sprache")
{
    // Liest jeden sichtbaren Text, jeden Hinweis und jeden vorgelesenen Namen, dann noch einmal nach dem Umschalten bei offener Ansicht.
    var lines = new List<string>(); var spoken = model.Settings.Language;
    void Read(string where, Window? of = null)
    {
        foreach (var control in (of ?? window).GetVisualDescendants().OfType<Control>().Where(one => one.IsEffectivelyVisible))
            foreach (var text in new[] { (control as TextBlock)?.Text, (control as TextBox)?.PlaceholderText, AutomationProperties.GetName(control), AutomationProperties.GetHelpText(control), ToolTip.GetTip(control) as string ?? (ToolTip.GetTip(control) as TextBlock)?.Text })
                if (!string.IsNullOrWhiteSpace(text)) lines.Add($"{spoken.Peek.Code()}\t{where}\t{text.ReplaceLineEndings(" ")}");
    }
    void Both(string where, Window? of = null)
    {
        Pump(4); Read(where, of); var before = lines.Count;
        spoken.Value = Language.German; Pump(4); Read(where, of); spoken.Value = Language.English; Pump(4); Read(where + " zurück", of);
        if (lines.Count == before) { Console.WriteLine($"LEER: {where}"); problems++; }
        if (args.Contains("--zeiten")) Console.WriteLine($"{clock.Elapsed.TotalSeconds:0.0} {where}");
    }
    model.Settings.IntroDone.Value = false; for (var step = 0; step <= TourStop.Last; step++) { model.Settings.IntroStep.Value = step; Both($"Einführung {step}"); }
    model.Settings.IntroDone.Value = true; Go(Page.Overview); Both("Übersicht leer");
    foreach (var page in Enum.GetValues<Page>()) { Go(page); Both($"{page} leer"); }
    model.Analyze(); Until(() => model.LastAnalysis.Peek is not null && !model.IsAnalyzing.Peek, "Untersuchung"); Go(Page.Overview); Both("Übersicht");
    Measure(); foreach (var tab in Enum.GetValues<StorageTab>()) { model.StorageTab.Value = tab; Both($"Speicher {tab}"); }
    var files = model.Storage.Value.Peek!.LargeFiles.Take(3).ToList();
    Go(Page.Duplicates); model.DuplicateMinimum.Value = 100 << 10; model.ScanDuplicates(); Until(() => model.Duplicates.State.Peek == ScanState.Done, "Doppeltes"); Both("Doppeltes"); Photos(); Both("Fotos");
    Go(Page.Cleanup); Until(() => model.Cleanup.State.Peek == ScanState.Done, "Einzelsuche"); Both("Einzeln");
    Go(Page.Apps); model.AppsTab.Value = AppsTab.Installed; Until(() => model.Apps.Peek.Count > 0 && !model.IsLoadingApps.Peek, "Programme"); model.Select(model.Apps.Peek.First(app => app.Name == "Doodle Desk")); Until(() => model.Leftovers.State.Peek == ScanState.Done, "Reste"); Both("Programm");
    model.AppsTab.Value = AppsTab.Startup; Until(() => model.Startup.Peek is not null, "Autostart"); Both("Autostart"); Go(Page.Care); Both("Wartung");
    model.ShowsSettings.Value = true; Both("Einstellungen"); model.ShowsSettings.Value = false; model.Inspect([model.Places.Downloads]); Both("Ordner angesehen"); model.Inspect([Path.Combine(model.Places.Downloads, "DoodleDesk-Setup.exe")]); Both("Datei angesehen"); model.Inspected.Value = [];
    model.Review(new(L("Remove these files?", "Diese Dateien entfernen?"), files.Select(file => Files.Removal(file)).ToList(), Files.CloudHint(files))); Both("Rückfrage"); model.CloseFlow();
    model.ReviewTrash(); Until(() => model.Flow.Peek is Flow.Trash, "Papierkorb"); Both("Papierkorb"); model.CloseFlow(); model.Preview.Value = files[0].Path; Both("Vorschau"); model.Preview.Value = null;
    // Alles darf wechseln, während es offen ist, auch jede Erklärung
    Go(Page.Guide); foreach (var mode in Enum.GetValues<CleanMode>()) { model.Guide.Start(mode); Until(() => model.Guide.Scan.State.Peek == ScanState.Done, "Suche"); Both($"Ansehen {mode}"); }
    foreach (var button in Enumerable.Range(0, 200)) { if (window.GetVisualDescendants().OfType<Button>().Where(one => one.IsEffectivelyVisible && (AutomationProperties.GetName(one) ?? "").StartsWith("About", StringComparison.Ordinal)).ElementAtOrDefault(button) is not { } about) break; about.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Pump(2); }
    Both("Erklärungen");
    model.Guide.Confirm(); Until(() => model.Guide.Now.Peek == GuidedRun.Step.Done, "Aufräumen"); Both("Ergebnis"); foreach (var tab in Enum.GetValues<HistoryTab>()) { model.HistoryTab.Value = tab; Go(Page.History); Both($"Verlauf {tab}"); }
    model.Settings.SimpleMode.Value = true; Go(Page.Guide); Both("Einfacher Modus"); model.Settings.SimpleMode.Value = false;
    var panel = new TrayPanel((_, _) => { }, () => { }); panel.Toggle(new(600, 700)); Both("Infobereich", panel); model.Network.Rehearsal = TimeSpan.FromSeconds(.3);
    foreach (var wish in new[] { "", "mittel", "schwach", "mobil", "hotspot", "offline", "server", "voll", "fehler" })
    {
        model.Network.Wish = wish; model.Network.Start(); if (wish == "") { var open = panel.GetVisualDescendants().OfType<Button>().First(one => (AutomationProperties.GetName(one) ?? "").StartsWith("Network", StringComparison.Ordinal)); open.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Read("Netz läuft", panel); }
        Until(() => !model.Network.IsRunning, wish); Both($"Netz {wish}", panel);
    }
    File.WriteAllLines(Path.Combine(target, "texte.txt"), lines); Console.WriteLine($"{lines.Count} Texte gelesen");
}

Console.WriteLine($"{part}: {(problems == 0 ? "alles in Ordnung" : $"{problems} Probleme")}, {clock.Elapsed.TotalSeconds:0} s");
return problems;
