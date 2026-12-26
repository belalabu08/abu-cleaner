// Zeichnet jede Ansicht mit Beispieldaten in Bilder, ganz ohne Bildschirm.
// Aufruf: „Abu Cleaner Bilder“ <Zielordner> --demo <Beispielordner> --teil seiten|weitere|rest|klicks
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

Motion.IsStill = true; LightField.Insists = part != "klicks";
AppBuilder.Configure<Application>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
var model = AbuCleaner.App.Program.Prepare(Application.Current!, ["--demo", root, "--frei", "34", .. part == "klicks" ? new[] { "--einfuehrung" } : []]);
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
model.Select(model.Apps.Peek.First(app => app.Name == "Skizzenbuch")); Until(() => model.Leftovers.State.Peek == ScanState.Done, "Reste"); Shot("17-programm");
model.AppsTab.Value = AppsTab.Startup; Until(() => model.Startup.Peek is not null, "Autostart"); Shot("18-autostart");
Go(Page.Care); Pump(10); Shot("19-wartung");
model.HistoryTab.Value = HistoryTab.Space; Go(Page.History); Shot("20-verlauf-platz"); model.HistoryTab.Value = HistoryTab.Cleaned; Shot("21-verlauf");

// Blätter und Rückfragen
Measure(); model.StorageTab.Value = StorageTab.Large;
var large = model.Storage.Value.Peek!.LargeFiles.Take(3).ToList();
model.Review(new("Diese Dateien entfernen?", large.Select(file => Files.Removal(file)).ToList(), Files.CloudHint(large))); Pump(); Shot("22-entfernen"); model.CloseFlow();
model.ReviewTrash(); Until(() => model.Flow.Peek is Flow.Trash, "Papierkorb"); Shot("23-papierkorb"); model.CloseFlow(); Pump();
model.ShowsSettings.Value = true; Shot("24-einstellungen"); Dark(true); Shot("25-einstellungen-dunkel"); Dark(false); model.ShowsSettings.Value = false;
model.Inspect([model.Places.Downloads]); Pump(20); Shot("26-ordner-geoeffnet"); model.Inspected.Value = [];
model.Asks.Value = new("Papierkorb-Inhalt endgültig löschen?", "3 Objekte · 1,2 GB. Das lässt sich nicht rückgängig machen.", "Endgültig löschen", () => { }); Shot("27-rueckfrage"); model.Asks.Value = null;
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
net.Wish = ""; Tap("Netzwerktest"); Right("Test läuft sofort", net.IsRunning && Shows("Test läuft …")); Shot("51-netz-laeuft", tray);
Tap("Abbrechen"); Right("Abbrechen", net.Now.Peek is NetworkState.Idle && Shows("Bereit")); Pump(200); Right("Abgebrochenes meldet sich nicht mehr", net.Now.Peek is NetworkState.Idle); Shot("52-netz-bereit", tray);
Tap("Testen"); tray.Toggle(default); Pump(5); Right("Läuft geschlossen weiter", !tray.IsVisible && net.IsRunning); Until(() => !net.IsRunning, "Test im Hintergrund"); Thread.Sleep(400);
tray.Toggle(new(600, 700)); Pump(20); Right("Ergebnis beim nächsten Öffnen", Shows("Sehr gut") && Shows("314") && Shows("88") && Shows("Stark")); Shot("53-netz-sehr-gut", tray);
Tap("Zurück"); Right("Ergebnis auf der Kachel", Shows("Sehr gut, 314 Mbit/s")); Shot("54-kachel", tray); Tap("Netzwerktest"); Right("Ergebnis wird gezeigt statt neu gemessen", !net.IsRunning && Shows("Sehr gut"));
foreach (var (wish, title, text) in new[] { ("gut", "Gut", "Kabel"), ("mittel", "Mittel", "Der Upload bremst"), ("schwach", "Schwach", "Näher am Router wird es besser"), ("mobil", "Gut", "Mobilfunk"), ("hotspot", "Datenvolumen sparen?", "Der Test braucht viel davon"), ("offline", "Keine Verbindung", "WLAN oder Kabel prüfen"), ("server", "Kein Internet", "Testserver antwortet nicht"), ("voll", "Testserver ausgelastet", "Versuch es später noch mal"), ("fehler", "Test fehlgeschlagen", "Versuch es noch mal") })
{
    net.Wish = wish; Tap("Neu testen"); Until(() => !net.IsRunning, wish); Pump(10); Right($"{wish}: {title}", Shows(title) && Shows(text)); Shot($"55-netz-{wish}", tray);
    if (wish == "hotspot") { Tap("Trotzdem testen"); Right("Trotzdem testen", net.IsRunning); Until(() => !net.IsRunning, "Hotspot"); Pump(10); Right("Ergebnis im Hotspot", Shows("Sehr gut")); }
}
tray.Toggle(default); Pump(5); Thread.Sleep(400); tray.Toggle(new(600, 700)); Pump(20); Right("Nach dem Schließen frisch", net.Now.Peek is NetworkState.Idle && Shows("RAM bereinigen")); Tap("Apps beenden"); Right("Apps beenden geht weiter", Shows("Apps im RAM")); Tap("Zurück"); Right("Zurück geht weiter", Shows("Papierkorb"));
}

Console.WriteLine($"{part}: {(problems == 0 ? "alles in Ordnung" : $"{problems} Probleme")}, {clock.Elapsed.TotalSeconds:0} s");
return problems;
