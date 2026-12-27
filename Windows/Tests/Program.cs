using System.Runtime.InteropServices;
using System.Text;
using AbuCleaner.Core;
using AbuCleaner.Tests;
using static AbuCleaner.Tests.Check;

Console.OutputEncoding = Encoding.UTF8;
// Die Prüfung läuft auf Deutsch, der Abschnitt „Sprachen“ prüft beide.
Current = Language.German;
if (Places.Argument(args, "--demo-anlegen") is { } demo) { DemoData.Create(demo); return 0; }
Console.WriteLine($"Abu Cleaner: Prüfung auf {RuntimeInformation.OSDescription}\nAlles passiert mit eigenen Testdateien, deine Dateien bleiben unberührt.\n");

var big = Box.Bytes(1_200_000, 1);
var isWindows = OperatingSystem.IsWindows();
string Where(Box box, string path) => (Fs.Relative(path, box.Places.Roaming) ?? Fs.Relative(path, box.Places.Local) ?? Fs.Relative(path, box.Root) ?? path).Replace('\\', '/');
string List(IEnumerable<string> names) => string.Join(", ", names);

Section("Sicherheitsregeln: persönliche Dateien", box =>
{
    var p = box.Policy;
    p.Check(box.File("Home/Documents/Film.mov"), RemovalScope.PersonalFile); Expect(true, "");
    Refuses(Refusal.ProtectedLocation, "Ordner Dokumente", () => p.Check(box.Places.Documents, RemovalScope.PersonalFile));
    Refuses(Refusal.ProtectedLocation, "Schlüssel", () => p.Check(box.File("Home/.ssh/id_ed25519"), RemovalScope.PersonalFile));
    Refuses(Refusal.ProtectedLocation, "AppData", () => p.Check(box.File("Home/AppData/Roaming/Tresor/login.db"), RemovalScope.PersonalFile));
    Refuses(Refusal.ProtectedLocation, "Registrierung des Benutzers", () => p.Check(box.File("Home/NTUSER.DAT"), RemovalScope.PersonalFile));
    Refuses(Refusal.InsidePackage, "Mediathek", () => p.Check(box.File("Home/Pictures/Fotos.photoslibrary/originals/a.jpg"), RemovalScope.PersonalFile));
    box.File("Home/Documents/Werkzeug/werkzeug.exe"); box.File("Home/Documents/Werkzeug/teil.dll");
    Refuses(Refusal.InsidePackage, "Datei in einem Programmordner", () => p.Check(box.File("Home/Documents/Werkzeug/daten/bild.png"), RemovalScope.PersonalFile));
    box.File("Home/Downloads/setup.exe"); box.File("Home/Downloads/lose.dll");
    p.Check(box.File("Home/Downloads/foto.jpg"), RemovalScope.PersonalFile); Expect(true, "Lose Programme machen Downloads nicht zum Programm");
    var system = isWindows ? Path.Combine(Environment.SystemDirectory, "kernel32.dll") : "/etc/hosts";
    Refuses(Refusal.OutsideAllowedArea, "Systemdatei", () => p.Check(system, RemovalScope.PersonalFile));
    Refuses(Refusal.OutsideAllowedArea, "Ausbruch mit ..", () => p.Check(Path.Combine([box.Places.Documents, .. Enumerable.Repeat("..", 14), .. Fs.Parts(system[Path.GetPathRoot(system)!.Length..])]), RemovalScope.PersonalFile));
    Refuses(Refusal.OutsideAllowedArea, "Relativer Pfad", () => p.Check("Film.mov", RemovalScope.PersonalFile));
    Refuses(Refusal.Missing, "Fehlende Datei", () => p.Check(box.At("Home/Documents/nix"), RemovalScope.PersonalFile));
    Refuses(Refusal.ProtectedLocation, "AppData durchsuchen", () => p.CheckSearchFolder(box.Places.AppData));
    Refuses(Refusal.OutsideAllowedArea, "System durchsuchen", () => p.CheckSearchFolder(Path.GetDirectoryName(system)!));
    Refuses(Refusal.OutsideAllowedArea, "Wurzel durchsuchen", () => p.CheckSearchFolder(Path.GetPathRoot(system)!));
});

Section("Sicherheitsregeln: Verweise auf andere Orte", box =>
{
    var secret = box.File("Home/AppData/Roaming/Tresor/login.db");
    var link = box.At("Home/Documents/Ordner");
    Box.Junction(link, Path.GetDirectoryName(secret)!);
    Refuses(Refusal.Symlink, "Verweis als Datei", () => box.Policy.Check(link, RemovalScope.PersonalFile));
    Refuses(Refusal.ProtectedLocation, "Datei hinter dem Verweis", () => box.Policy.Check(Path.Combine(link, "login.db"), RemovalScope.PersonalFile));
    Directory.CreateDirectory(box.At("Home/AppData/Local/npm-cache"));
    var cache = box.At("Home/AppData/Local/npm-cache/_cacache");
    Box.Junction(cache, box.Places.Documents);
    Refuses(Refusal.Symlink, "Zwischenspeicher zeigt auf Dokumente", () => box.Policy.Check(cache, RemovalScope.Cleanup));
    Expect(Walker.Size(box.Places.Documents).Files == 0, "Beim Messen wird Verweisen nicht gefolgt");
    Expect(new DuplicateScanner(box.Places).Scan(box.Places.Home, 1, new ScanMeter()).Groups.Count == 0, "Bei der Suche auch nicht");
});

Section("Sicherheitsregeln: Aufräumen, Programme, Reste", box =>
{
    var p = box.Policy;
    void Allowed(string path, RemovalScope scope) { try { p.Check(path, scope); Expect(true, ""); } catch (RefusalException error) { Expect(false, $"{path}: {error.Refusal}"); } }
    Allowed(box.Folder("Home/AppData/Local/Google/Chrome/User Data/Profile 1/Cache/a"), RemovalScope.Cleanup);
    Allowed(box.Folder("Home/AppData/Local/npm-cache/_cacache/a"), RemovalScope.Cleanup);
    Allowed(box.Folder("Home/AppData/Roaming/Funk/logs/a.log"), RemovalScope.Cleanup);
    var cache = box.Folder("Home/AppData/Roaming/Funk/Cache/a");
    Refuses(Refusal.OutsideAllowedArea, "„Cache“ ohne eingebauten Browser", () => p.Check(cache, RemovalScope.Cleanup));
    box.File("Home/AppData/Roaming/Funk/Local State");
    Allowed(cache, RemovalScope.Cleanup);
    Refuses(Refusal.SystemItem, "Browserprofil selbst", () => p.Check(box.At("Home/AppData/Local/Google/Chrome/User Data/Profile 1"), RemovalScope.Cleanup));
    Refuses(Refusal.SystemItem, "Anmeldedaten im Profil", () => p.Check(box.File("Home/AppData/Local/Google/Chrome/User Data/Profile 1/Login Data"), RemovalScope.Cleanup));
    Refuses(Refusal.SystemItem, "Ordner von Windows", () => p.Check(box.Folder("Home/AppData/Local/Microsoft/logs/a"), RemovalScope.Cleanup));
    Refuses(Refusal.SystemItem, "Store-Apps", () => p.Check(box.Folder("Home/AppData/Local/Packages/Cache/a"), RemovalScope.Cleanup));
    Refuses(Refusal.OutsideAllowedArea, "AppData selbst", () => p.Check(box.Places.Local, RemovalScope.Cleanup));
    Refuses(Refusal.SystemItem, "Temp selbst", () => p.Check(box.Places.Temporary, RemovalScope.Cleanup));
    Refuses(Refusal.OutsideAllowedArea, "Tief im Temp-Ordner", () => p.Check(box.File("Home/AppData/Local/Temp/Ordner/x"), RemovalScope.Cleanup));
    Refuses(Refusal.OutsideAllowedArea, "Dokument als Zwischenspeicher", () => p.Check(box.File("Home/Documents/a.exe"), RemovalScope.Cleanup));
    Refuses(Refusal.OutsideAllowedArea, "Foto in Downloads", () => p.Check(box.File("Home/Downloads/a.jpg"), RemovalScope.Cleanup));
    Refuses(Refusal.OutsideAllowedArea, "Benutzerordner", () => p.Check(box.Places.Home, RemovalScope.Cleanup));

    Refuses(Refusal.OutsideAllowedArea, "Programmordner wird nie verschoben", () => p.Check(box.App("Notizblock").Folder!, RemovalScope.App));
    Refuses(Refusal.SystemItem, "Laufzeit vieler Programme", () => SafetyPolicy.CheckProgram("x", "Microsoft Visual C++ 2022 Redistributable"));
    Refuses(Refusal.OwnApp, "Eigenes Programm", () => SafetyPolicy.CheckProgram("AbuCleaner", "Abu Cleaner"));

    Allowed(box.Folder("Home/AppData/Roaming/Notizblock/a"), RemovalScope.Leftover);
    Allowed(box.Folder("Home/AppData/Local/Programs/Notizblock/a"), RemovalScope.Leftover);
    Refuses(Refusal.SystemItem, "Daten von Windows", () => p.Check(box.At("Home/AppData/Local/Microsoft"), RemovalScope.Leftover));
    Refuses(Refusal.SystemItem, "Teil von Windows", () => p.Check(box.Folder("Home/AppData/Roaming/Microsoft/Credentials/a"), RemovalScope.Leftover));
    Refuses(Refusal.OwnApp, "Eigene Daten", () => p.Check(box.Folder("Home/AppData/Local/Abu Cleaner/a"), RemovalScope.Leftover));
    Refuses(Refusal.OutsideAllowedArea, "Tief verschachtelt", () => p.Check(box.Folder("Home/AppData/Roaming/Notizblock/tief/unten/x"), RemovalScope.Leftover));
    Refuses(Refusal.OutsideAllowedArea, "Lose Datei", () => p.Check(box.File("Home/AppData/Roaming/lose.db"), RemovalScope.Leftover));
});

Section("Entfernen, Verlauf und Zurücklegen", box =>
{
    var service = box.Service;
    var path = box.File("Home/Documents/Bericht.pdf", "Inhalt"u8.ToArray());
    var report = service.Remove([box.Item(path, RemovalScope.PersonalFile)]);
    Expect(report.Removed.Count == 1 && report.Failed.Count == 0, "Entfernen klappt");
    Expect(!Fs.Exists(path) && Fs.Exists(report.Removed[0].TrashPath), "Liegt im Papierkorb");
    Expect(box.Bin.Contents()?.Single() is { Name: "Bericht.pdf" } item && Fs.Same(item.Origin, path), "Papierkorb kennt Namen und Herkunft");
    Expect(box.History.Entries.Count == 1, "Verlauf ist gespeichert");
    box.File("Home/Documents/Bericht.pdf", "Neu"u8.ToArray());
    try { service.Restore(report.Removed[0]); Expect(false, "Überschreibt nichts"); } catch (RestoreException error) { Expect(error.Problem == RestoreProblem.Occupied, "Meldet belegten Ort"); }
    Expect(File.ReadAllText(path) == "Neu", "Neue Datei unverändert");
    File.Delete(path);
    service.Restore(report.Removed[0]);
    Expect(File.ReadAllText(path) == "Inhalt" && !Fs.Exists(RecycleBin.InfoFile(report.Removed[0].TrashPath)), "Zurückgelegt");
    Expect(box.History.Entries[0].RestoredAt is not null, "Als zurückgelegt vermerkt");
    try { service.Restore(report.Removed[0]); Expect(false, "Zweimal geht nicht"); } catch (RestoreException error) { Expect(error.Problem == RestoreProblem.Gone, "Meldet leeren Papierkorb"); }

    var again = service.Remove([box.Item(path, RemovalScope.PersonalFile)]).Removed[0];
    File.WriteAllText(again.TrashPath, "etwas ganz anderes");
    if (Fs.Stat(again.TrashPath)?.Index == again.Stamp!.Index) File.Move(again.TrashPath, again.TrashPath + "x");
    File.WriteAllText(again.TrashPath, "etwas ganz anderes");
    try { service.Restore(again); Expect(false, "Fremdes wird nicht zurückgelegt"); } catch (RestoreException error) { Expect(error.Problem == RestoreProblem.Replaced, "Meldet Vertauschtes"); }
});

Section("Geänderte Dateien bleiben liegen", box =>
{
    var path = box.File("Home/Documents/Entwurf.txt");
    var item = box.Item(path, RemovalScope.PersonalFile);
    File.WriteAllText(path, "inzwischen weitergeschrieben");
    var report = box.Service.Remove([item]);
    Expect(report.Removed.Count == 0 && report.Failed.Count == 1 && Fs.Exists(path), "Nicht entfernt");
    Expect(report.Failed[0].Message.Text == new RefusalException(Refusal.Changed).Message, "Grund genannt");
});

Section("Beschädigter Verlauf geht nicht verloren", box =>
{
    box.File("Home/AppData/Local/Abu Cleaner/verlauf.json", "kaputt"u8.ToArray());
    Expect(box.History.Entries.Count == 0, "Startet leer");
    Expect(Fs.Children(box.Places.Support).Any(path => path.Contains("beschaedigt")), "Alte Datei aufgehoben");
});

Section("Aufräum-Suche", box =>
{
    foreach (var name in new[] { "Musik", "Offen", "Klein" }) { box.File($"Home/AppData/Roaming/{name}/Local State"); box.File($"Home/AppData/Roaming/{name}/Cache/daten", name == "Klein" ? new byte[10] : big); }
    box.File("Home/AppData/Roaming/OhneBrowser/Cache/daten", big);
    box.File("Home/AppData/Local/Microsoft/Beispiel/daten", big);
    box.File("Home/AppData/Local/Unbekannt/daten", big);
    box.File("Home/AppData/Local/Notenblatt/logs/lauf.log", big);
    box.File("Home/AppData/Local/Tagebuch/logs/eintrag.db", big);
    box.File("Home/AppData/Local/CrashDumps/spiel.exe.4711.dmp", big);
    box.File("Home/Downloads/Alt.exe", big, 40); box.File("Home/Downloads/Neu.exe", big, 2); box.File("Home/Downloads/Foto.jpg", big, 400); box.File("Home/Downloads/Rest.crdownload", big, 20);
    var items = new CleanupScanner(box.Places).Scan(Box.OpenApp, new ScanMeter());
    var names = items.Select(item => Where(box, item.Path)).ToHashSet();
    Expect(names.SetEquals(["Musik/Cache", "Offen/Cache", "Notenblatt/logs", "CrashDumps/spiel.exe.4711.dmp", "Home/Downloads/Alt.exe", "Home/Downloads/Rest.crdownload"]), $"Nur Erwartetes: {List(names)}");
    Expect(items.First(item => item.Title == "Offen").InUseBy == "Offen", "Laufendes Programm erkannt");
    Expect(items.Where(item => item.Recommended).Select(item => item.Title).ToHashSet().SetEquals(["Musik", "Notenblatt", "spiel"]), "Nur Unbedenkliches empfohlen");
    Expect(items.All(item => box.Policy.Allows(item.Path, RemovalScope.Cleanup)), "Alles Gefundene darf auch entfernt werden");
    Expect(CleanupScanner.User("Discord", "/x/Discord", [new("discord", "Discord", null)]) == "Discord" && CleanupScanner.User("ab", "/x/ab", [new("ab", "ab", null)]) is null, "Zuordnung zu Programmen");
});

Section("Jede Regel hat einen erlaubten Ort und eine Erklärung", box =>
{
    foreach (var rule in CacheRules.All) box.File((rule.Base switch { 'L' => "Home/AppData/Local/", 'R' => "Home/AppData/Roaming/", _ => "Home/" }) + rule.Pattern.Replace("*", "Muster").Replace('\\', '/') + "/daten", new byte[20]);
    var vague = Explanation.Of(new CleanupItem("/x", CleanupKind.Caches, "Muster", "unbekannt", 1, true, null, new FileStamp(1, 1, true, 0, 0))).Effect;
    foreach (var rule in CacheRules.All)
    {
        var path = rule.Find(box.Places).FirstOrDefault();
        Expect(path is not null && box.Policy.Allows(path, RemovalScope.Cleanup) && CacheRules.For(path, box.Places) is not null, $"Regel {rule.Pattern}");
        var text = Explanation.Of(new CleanupItem("/x", rule.Kind, rule.Title, rule.Id, 1, true, null, new FileStamp(1, 1, true, 0, 0)));
        Expect(rule.Id == "program" || text.Effect != vague, $"Eigener Text für {rule.Id}");
        Expect(!rule.Pattern.EndsWith("User Data") && rule.Pattern.Split('\\').Last() != "*", $"Nie ein ganzes Profil: {rule.Pattern}");
    }
    Expect(new CleanupScanner(box.Places) { Minimum = 0 }.Scan([], new ScanMeter()).Count >= CacheRules.All.Count, "Suche findet alle Orte");
});

Section("Speicherkarte", box =>
{
    var video = box.File("Home/Videos/Urlaub/Strand.mov", Box.Bytes(60_000_000, 2));
    box.File("Home/Documents/Text.pdf", Box.Bytes(3_000_000, 1));
    box.File("Home/AppData/Local/gross", Box.Bytes(4_000_000, 3));
    box.File("Home/.versteckt/gross.mov", Box.Bytes(3_000_000, 4));
    box.File("Home/Pictures/Fotos.photoslibrary/originals/bild.jpg", Box.Bytes(5_000_000, 5));
    box.File("Home/Documents/Werkzeug/werkzeug.exe", Box.Bytes(2_000_000, 6)); box.File("Home/Documents/Werkzeug/teil.dll", Box.Bytes(2_000_000, 7));
    var mapper = new StorageMapper(box.Places);
    var map = mapper.Scan(box.Places.Home, new ScanMeter());
    var measured = Walker.Size(box.Places.Home);
    Expect(map.Root.Bytes == measured.Bytes && map.Root.Files == measured.Files, $"Summe stimmt: {map.Root.Bytes} / {measured.Bytes}");
    Expect(Path.GetFileName(map.Root.Children[0].Path) == "Videos" && Path.GetFileName(map.Root.Children[0].Children[0].Path) == "Urlaub", "Größter Ordner zuerst, Unterordner erhalten");
    var library = map.Root.Children.First(child => child.Path.EndsWith("Pictures")).Children.First();
    Expect(library.IsPackage && library.Children.Count == 0, "Mediathek ist ein Objekt");
    Expect(map.Root.Children.First(child => child.Path.EndsWith("Documents")).Children.Any(child => child.IsPackage), "Programmordner ist ein Objekt");
    Expect(map.LargeFiles.Select(file => file.Path).SequenceEqual([video]), "Große persönliche Datei");
    long Total(FileKind kind) => map.Kinds.FirstOrDefault(usage => usage.Kind == kind)?.Bytes ?? 0;
    Expect(Total(FileKind.Video) is >= 60_000_000 and < 61_000_000, "Versteckte Ordner zählen nicht als Videos");
    Expect(Total(FileKind.Photo) >= 5_000_000, "Mediathek zählt als Fotos");
    Expect(map.Usage(StorageCategory.Media, box.Places) >= 60_000_000 && map.Usage(StorageCategory.AppData, box.Places) >= 4_000_000, "Kategorie aus der Karte");
    Expect(mapper.FilesIn(box.Places.Documents).Count == 1, "Dateien eines Ordners");
    Refuses(Refusal.ProtectedLocation, "AppData als Ziel", () => mapper.Scan(box.Places.AppData, new ScanMeter()));

    var root = new FolderNode(box.At("Home")) { Bytes = 150, Files = 6 };
    var a = new FolderNode(box.At("Home/A")) { Bytes = 100, Files = 4 };
    a.Children.Add(new FolderNode(box.At("Home/A/B")) { Bytes = 70, Files = 3 }); root.Children.Add(a);
    var small = new StorageMap(root);
    string file = box.At("Home/A/B/x"), other = box.At("Home/AB/x");
    small.Remove(new HashSet<string> { file }, new Dictionary<string, long> { [file] = 30, [other] = 5 });
    Expect(root.Bytes == 120 && root.Children[0].Bytes == 70 && root.Children[0].Children[0].Bytes == 40, "Entferntes verkleinert die Ordner darüber");
    small.Remove(new HashSet<string> { a.Path }, new Dictionary<string, long> { [a.Path] = 70 });
    Expect(root.Bytes == 50 && root.Children.Count == 0, "Entfernter Ordner verschwindet");
});

Section("Ähnliche Fotos", box =>
{
    var original = box.File("Home/Pictures/See.jpg", Scenes.Picture(11));
    var small = box.File("Home/Pictures/See klein.jpg", Scenes.Picture(11, 900, 600, quality: 92));
    box.File("Home/Pictures/See Serie.jpg", Scenes.Picture(11, tint: 0.05f, shift: 6));
    box.File("Home/Pictures/See Kopie.jpg", Scenes.Picture(11)); // exakte Kopie gehört zu den Duplikaten
    for (ulong seed = 20; seed < 60; seed++) box.File($"Home/Pictures/Bild {seed}.jpg", Scenes.Picture(seed));
    var result = new SimilarPhotoScanner(box.Places).Scan(box.Places.Home, new ScanMeter());
    Expect(result.Examined == 44, $"Alle Fotos angesehen: {result.Examined}");
    Expect(result.Groups.Count == 1, $"Eine Gruppe, verschiedene Bilder bleiben getrennt: {List(result.Groups.Select(group => "[" + List(group.Photos.Select(photo => photo.File.Name)) + "]"))}");
    Expect(result.Groups.FirstOrDefault()?.Photos.Count == 3, "Verkleinerung und Serie erkannt, exakte Kopie nicht doppelt");
    Expect(result.Groups.FirstOrDefault()?.Photos[0].Width == 1200, "Beste Auflösung zuerst");
    Expect(box.Service.Remove([box.Item(small, RemovalScope.PersonalFile, companion: original), box.Item(original, RemovalScope.PersonalFile, companion: small)]).Removed.Count == 0, "Nie die ganze Gruppe");
    Expect(box.Service.Remove([box.Item(small, RemovalScope.PersonalFile, companion: original)]).Removed.Count == 1 && Fs.Exists(original), "Einzelnes Foto entfernt");
    using var turned = Pictures.Fit(new SkiaSharp.SKBitmap(40, 20), 40, SkiaSharp.SKEncodedOrigin.RightTop);
    Expect(turned is { Width: 20, Height: 40 }, "Gedrehte Aufnahmen stehen aufrecht");
});

Section("Papierkorb leeren löscht nur Angezeigtes", box =>
{
    var trasher = new FolderTrasher(box.Places.DemoBin!);
    string one = trasher.Trash(box.File("Home/Documents/alt.txt", Box.Bytes(10_000, 1))), folder = trasher.Trash(box.Folder("Home/Documents/Ordner/tief.txt"));
    var outside = box.File("Home/Documents/wichtig.txt");
    var holder = Path.GetDirectoryName(box.File("Home/Documents/MitVerweis/a.txt"))!;
    Box.Junction(Path.Combine(holder, "Verweis"), box.Places.Documents);
    var tricky = trasher.Trash(holder);
    File.SetAttributes(one, FileAttributes.ReadOnly);
    var emptier = new TrashEmptier(box.Bin);
    var shown = emptier.Contents() ?? [];
    Expect(shown.Count == 3 && shown.Any(item => item.Name == "Ordner"), "Inhalt gelesen");
    var later = trasher.Trash(box.File("Home/Documents/spaeter.txt"));
    var stamp = FileStamp.Of(outside)!;
    var report = emptier.Delete([.. shown, new(outside, "wichtig.txt", outside, 1, stamp), new(Path.Combine(box.Places.DemoBin!, "..", "Home", "Documents", "wichtig.txt"), "wichtig.txt", outside, 1, stamp)]);
    Expect(!Fs.Exists(one) && !Fs.Exists(folder) && !Fs.Exists(tricky), "Angezeigtes gelöscht, auch Schreibgeschütztes");
    Expect(Fs.Exists(later), "Später Hinzugekommenes bleibt");
    Expect(Fs.Exists(outside) && report.Failed == 2, "Außerhalb des Papierkorbs wird nie gelöscht, auch nicht hinter Verweisen");
    Expect(report.Deleted.Count == 3 && Fs.Children(box.Places.DemoBin!).Count == 2, "Bericht stimmt, Begleitdateien sind weg");
});

Section("Sitzungen und geleerter Papierkorb", box =>
{
    var service = box.Service;
    var report = service.Remove([box.Item(box.File("Home/Documents/a.txt"), RemovalScope.PersonalFile), box.Item(box.File("Home/Documents/b.txt"), RemovalScope.PersonalFile)]);
    service.History.MarkEmptied(new HashSet<string>(Fs.PathComparer) { report.Removed[0].TrashPath }, DateTime.Now);
    var sessions = SessionReport.Group(box.History.Entries);
    Expect(sessions.Count == 1 && sessions[0].Entries.Count == 2, "Eine Sitzung");
    Expect(sessions[0].Entries.Count(entry => entry.CanRestore) == 1, "Gelöschtes lässt sich nicht zurücklegen");
});

Section("Speicherplatz-Verlauf", box =>
{
    var store = new SpaceHistory(box.Places); var start = new DateTime(2026, 9, 1, 12, 0, 0);
    for (var step = 0; step < 3; step++) store.Record(new VolumeInfo(100, 50 + step * 10), start.AddDays(step));
    store.Record(new VolumeInfo(100, 90), start.AddDays(2).AddMinutes(1));
    var samples = new SpaceHistory(box.Places).Samples;
    Expect(samples.Select(sample => sample.Available).SequenceEqual([50L, 60, 90]), "Ein Wert pro Tag");
    Expect(SpaceHistory.Change(samples, 30, start.AddDays(2))?.Bytes == 40, "Veränderung");
});

Section("Temporäre Dateien und Vorschläge", box =>
{
    box.File("Home/AppData/Local/Temp/rest.bin", big, 20); box.File("Home/AppData/Local/Temp/frisch.bin", big, 1);
    box.File("Home/AppData/Local/Temp/gemischt/alt.bin", big, 20); box.File("Home/AppData/Local/Temp/gemischt/neu.bin", big, 1);
    box.File("Home/Downloads/Alt.exe", big, 40);
    var items = new CleanupScanner(box.Places).Scan([], new ScanMeter());
    Expect(items.Where(item => item.Kind == CleanupKind.Temporary).Select(item => item.Title.Text).SequenceEqual(["rest.bin"]), "Nur Altes");
    var list = Advisor.Suggestions(items, null, [], [], new Dictionary<string, long>());
    Expect(list.Select(item => item.Kind).SequenceEqual([SuggestionKind.Rebuildable, SuggestionKind.Installers]) && list[0].Risk == Risk.Low, "Vorschläge nach Risiko");
    Expect(Advisor.Suggestions([], null, null, [], new Dictionary<string, long>()).Count == 0, "Ohne Anlass kein Vorschlag");
    var app = box.App("Alt") with { LastUsed = DateTime.Now.AddDays(-300) };
    Expect(Advisor.IsUnused(app, DateTime.Now) && !Advisor.IsUnused(app with { LastUsed = null }, DateTime.Now) && !Advisor.IsUnused(app, DateTime.Now, [Path.Combine(app.Folder!, "Alt.exe")]), "Unbenutzt nur mit echtem Datum");
});

void FillGuided(Box box)
{
    foreach (var name in new[] { "Musik", "Offen" }) { box.File($"Home/AppData/Roaming/{name}/Local State"); box.File($"Home/AppData/Roaming/{name}/Cache/daten", big); }
    box.File("Home/AppData/Roaming/Klein/Local State"); box.File("Home/AppData/Roaming/Klein/Cache/daten", Box.Bytes(200_000, 2));
    box.File("Home/AppData/Local/Google/Chrome/User Data/Default/Cache/daten", big);
    box.File("Home/AppData/Local/JetBrains/Idea/caches/daten", big);
    box.File("Home/AppData/Local/ms-playwright/daten", big);
    box.File("Home/AppData/Local/Microsoft/Beispiel/daten", big);
    box.File("Home/AppData/Local/Notenblatt/logs/lauf.log", big);
    box.File("Home/AppData/Local/npm-cache/_cacache/daten", big);
    box.File("Home/AppData/Local/Temp/rest.bin", big, 20);
    box.File("Home/Downloads/Alt.exe", Box.Bytes(1_300_000, 3), 40); box.File("Home/Documents/Alt Kopie.exe", Box.Bytes(1_300_000, 3), 40);
    box.File("Home/Downloads/Rest.crdownload", Box.Bytes(1_100_000, 4), 20);
    box.File("Home/Documents/Vertrag.pdf", Box.Bytes(1_500_000, 5), 50); box.File("Home/Downloads/Vertrag (1).pdf", Box.Bytes(1_500_000, 5));
    new FolderTrasher(box.Places.DemoBin!).Trash(box.File("Home/Documents/alt.txt", Box.Bytes(10_000, 6)));
    var run = new RegistryPlace(Hive.User, StartupScanner.Run);
    box.Registry.Set(run, "Tot", new RegistryData(Text: $"\"{box.At("Program Files/weg/dienst.exe")}\" --start"));
    box.Registry.Set(run, "Extern", new RegistryData(Text: isWindows ? @"Q:\Weg\dienst.exe" : "Q:\\Weg\\dienst.exe"));
}
HashSet<string> Names(Box box, GuidedFindings found, GuidedKind kind) => (found.Groups.FirstOrDefault(group => group.Kind == kind)?.Items ?? []).Select(item => item.Delete is { } trash ? trash.Name : item.Move!.Startup is { } startup ? startup.Label : Where(box, item.Path)).ToHashSet();
HashSet<string> Chosen(Box box, GuidedFindings found) => found.Items.Where(item => item.Preselected).Select(item => item.Move!.Startup is { } startup ? startup.Label : Where(box, item.Path)).ToHashSet();
const string chrome = "Google/Chrome/User Data/Default/Cache", idea = "JetBrains/Idea/caches";

Section("Geführt: Schnell", box =>
{
    FillGuided(box);
    var found = box.Guided(CleanMode.Quick);
    Expect(found.Groups.Select(group => group.Kind).SequenceEqual([GuidedKind.Caches, GuidedKind.Logs, GuidedKind.Temporary, GuidedKind.Partials, GuidedKind.Installers, GuidedKind.Trash]), $"Bereiche: {List(found.Groups.Select(group => group.Kind.ToString()))}");
    Expect(Names(box, found, GuidedKind.Caches).SetEquals(["Musik/Cache", chrome]), $"Zwischenspeicher: {List(Names(box, found, GuidedKind.Caches))}");
    Expect(found.BusyApps.SequenceEqual(["Offen"]) && found.BusyBytes > 1_000_000, "Laufendes Programm bleibt außen vor");
    Expect(Chosen(box, found).SetEquals(["Musik/Cache", chrome, "Notenblatt/logs", "Temp/rest.bin", "Home/Downloads/Rest.crdownload"]), $"Vorauswahl: {List(Chosen(box, found))}");
    Expect(!found.IsPartial && found.TrashIsReadable, "Vollständig");
    var late = new GuidedScanner(box.Places, box.Registry) { QuickLimit = TimeSpan.FromSeconds(-1) }.Scan(CleanMode.Quick, [], true, new ScanMeter());
    Expect(late.IsPartial && Names(box, late, GuidedKind.Caches).Count == 0, "Nach Ablauf der Zeit als unvollständig gemeldet");
});

Section("Geführt: Gründlich", box =>
{
    FillGuided(box);
    var found = box.Guided(CleanMode.Thorough);
    Expect(Names(box, found, GuidedKind.Caches).SetEquals(["Musik/Cache", "Klein/Cache", chrome, idea, "ms-playwright"]), $"Zwischenspeicher: {List(Names(box, found, GuidedKind.Caches))}");
    Expect(Names(box, found, GuidedKind.Developer).SetEquals(["npm-cache/_cacache"]), "Entwicklerdaten");
    Expect(Names(box, box.Guided(CleanMode.Thorough, false), GuidedKind.Developer).Count == 0, "Einfacher Modus ohne Entwicklerdaten");
    Expect(Names(box, found, GuidedKind.Startup).SetEquals(["Tot"]), $"Verwaister Autostart, nicht der auf fehlendem Laufwerk: {List(Names(box, found, GuidedKind.Startup))}");
    Expect(Names(box, found, GuidedKind.Duplicates).SetEquals(["Home/Downloads/Vertrag (1).pdf"]), $"Kopie statt Original, nichts doppelt gelistet: {List(Names(box, found, GuidedKind.Duplicates))}");
    Expect(!Chosen(box, found).Overlaps(["ms-playwright", "Home/Downloads/Alt.exe", "Home/Downloads/Vertrag (1).pdf"]) && found.Items.All(item => item.Delete is null || !item.Preselected), "Persönliches ist nicht vorausgewählt");
    Expect(found.Items.Select(item => item.Path).Distinct(Fs.PathComparer).Count() == found.Items.Count(), "Jedes Objekt nur einmal");
});

bool Stands(Box box, GuidedItem item) => item.Move?.Startup is { File: null } startup ? box.Registry.Values(startup.Place!)?.ContainsKey(startup.Label) == true : Fs.Exists(item.Path);

Section("Geführt: Bereinigen, freigeben, zurücklegen", box =>
{
    FillGuided(box);
    var found = box.Guided(CleanMode.Thorough); var items = found.Items.ToList();
    Expect(items.All(item => Stands(box, item)), "Suche verändert nichts");
    var safe = items.Where(item => item.Preselected).ToList();
    var report = box.Cleaner.Run(safe, Box.OpenApp, new ScanMeter());
    Expect(report.Removal.Failed.Count == 0 && report.Removal.Removed.Count == safe.Count && report.Trash.Deleted.Count == 0, $"Auswahl verschoben: {List(report.Removal.Failed.Select(failure => failure.Message.Text))}");
    Expect(safe.All(item => !Stands(box, item)) && items.Where(item => !item.Preselected).All(item => Stands(box, item)), "Nicht Gewähltes bleibt");
    var back = report.Removal.Removed.First(entry => entry.Kind == HistoryKind.File); var startup = report.Removal.Removed.First(entry => entry.Kind == HistoryKind.Startup);
    box.Service.Restore(back); box.Service.Restore(startup);
    Expect(box.Registry.Values(new(Hive.User, StartupScanner.Run))!["Tot"].Text!.EndsWith("--start"), "Autostart-Eintrag unverändert zurück");
    var freed = box.Cleaner.Release(report.Removal.Removed, new ScanMeter());
    Expect(freed.Deleted.Count == safe.Count - 2 && freed.Failed == 0, $"Nur Aufgeräumtes gelöscht: {freed.Deleted.Count} von {safe.Count}, {freed.Failed} Fehler");
    Expect(Fs.Exists(back.OriginalPath) && box.Bin.Contents()!.Single().Name == "alt.txt", "Zurückgelegtes und fremder Papierkorb-Inhalt bleiben");
    Expect(box.History.Entries.Count(entry => entry.CanRestore) == 0, "Verlauf weiß, was gelöscht ist");
});

Section("Geführt: Papierkorb und Kopien nur auf Wunsch", box =>
{
    FillGuided(box);
    var report = box.Cleaner.Run(box.Guided(CleanMode.Thorough).Items.ToList(), [], new ScanMeter());
    Expect(report.Removal.Failed.Count == 0, $"Alles gewählt: {List(report.Removal.Failed.Select(failure => failure.Item.Title + ": " + failure.Message))}");
    Expect(report.Trash.Deleted.Count == 1 && box.Bin.Contents()!.All(item => item.Name != "alt.txt"), "Papierkorb-Inhalt gelöscht");
    Expect(Fs.Exists(box.At("Home/Documents/Vertrag.pdf")) && Fs.Exists(box.At("Home/Documents/Alt Kopie.exe")), "Je eine Fassung bleibt");
    Expect(Fs.Exists(box.At("Home/AppData/Roaming/Offen/Cache")), "Daten des laufenden Programms bleiben");
});

Section("Geführt: nichts da, Fehler, Abbruch", box =>
{
    foreach (var mode in Enum.GetValues<CleanMode>()) Expect(box.Guided(mode).Groups.Count == 0, $"Leer: {mode}");
    FillGuided(box);
    var safe = box.Guided(CleanMode.Quick).Items.Where(item => item.Preselected).ToList();
    // Verschwunden, verändert, gesperrt und inzwischen in Benutzung
    File.Delete(box.At("Home/AppData/Local/Temp/rest.bin"));
    box.File("Home/Downloads/Rest.crdownload", Box.Bytes(1_100_001, 8));
    var logs = box.At("Home/AppData/Local/Notenblatt/logs");
    using (Box.Lock(logs, Path.Combine(logs, "lauf.log")))
    {
        var report = box.Cleaner.Run(safe, [new("chrome", "Google Chrome")], new ScanMeter());
        // Wine verschiebt Ordner auch dann, wenn darin eine Datei geöffnet ist. Windows verweigert das.
        if (WindowsOnly.IsWine) { Skip("Ordner mit geöffneter Datei"); return; }
        Expect(report.Removal.Removed.Select(entry => entry.Title).SequenceEqual(["Musik: Zwischenspeicher"]), $"Rest läuft weiter: {List(report.Removal.Removed.Select(entry => entry.Title))}");
        Expect(report.Removal.Failed.Count == 4, $"Vier Gründe: {List(report.Removal.Failed.Select(failure => failure.Message.Text))}");
        Expect(Fs.Exists(logs), "Gesperrtes bleibt");
    }
    using var stopped = new CancellationTokenSource(); stopped.Cancel();
    foreach (var mode in Enum.GetValues<CleanMode>())
        try { new GuidedScanner(box.Places, box.Registry).Scan(mode, [], true, new ScanMeter(), stopped.Token); Expect(false, $"Suche bricht ab: {mode}"); } catch (OperationCanceledException) { Expect(true, ""); }
    var rest = box.Guided(CleanMode.Thorough).Items.ToList();
    var halted = box.Cleaner.Run(rest, [], new ScanMeter(), stopped.Token);
    Expect(halted.WasStopped && !halted.DidAnything && rest.All(item => Stands(box, item)), "Abbruch rührt nichts mehr an");
    // Abbruch nach dem zweiten Objekt: Das Erledigte ist verzeichnet, der Rest bleibt liegen.
    using var midway = new CancellationTokenSource();
    var service = new RemovalService(box.Policy, new StoppingTrasher(new FolderTrasher(box.Places.DemoBin!), midway), box.History, box.Registry, new DemoUninstaller(box.Registry, box.Places));
    var half = new GuidedCleaner(box.Places, service, new TrashEmptier(box.Bin)).Run(rest, [], new ScanMeter(), midway.Token);
    Expect(half.Removal.Removed.Count == 2 && half.WasStopped && half.Trash.Deleted.Count == 0, $"Mittendrin angehalten: {half.Removal.Removed.Count}");
    Expect(rest.Count(item => Stands(box, item)) == rest.Count - 2, "Rest bleibt liegen");
    foreach (var entry in half.Removal.Removed) box.Service.Restore(entry);
    Expect(rest.All(item => Stands(box, item)), "Alles zurückgelegt");
});

Section("Duplikate", box =>
{
    var content = Box.Bytes(300_000, 7);
    var original = box.File("Home/Documents/Vertrag.pdf", content, 50); var copy = box.File("Home/Downloads/Vertrag (1).pdf", content);
    var similar = content.ToArray(); similar[150_000] ^= 1; // gleiche Größe, gleicher Anfang, gleiches Ende
    box.File("Home/Documents/Fast gleich.pdf", similar);
    box.File("Home/Documents/projekt/node_modules/x.pdf", content);
    box.File("Home/Documents/Programm/a.exe"); box.File("Home/Documents/Programm/a.dll"); box.File("Home/Documents/Programm/daten.pdf", content);
    var hard = box.At("Home/Documents/Hart.pdf"); Box.HardLink(hard, copy);
    var result = new DuplicateScanner(box.Places).Scan(box.Places.Home, 100_000, new ScanMeter());
    Expect(result.Groups.Count == 1 && result.Groups[0].Files.Count == 2, $"Eine Gruppe, harter Link zählt einmal, Programmordner bleiben außen vor: {List(result.Groups.SelectMany(group => group.Files).Select(file => file.Name))}");
    Expect(Fs.Same(result.Groups[0].Keeper, original), "Original vorgeschlagen");
    Expect(result.Groups[0].Savings(new HashSet<string> { result.Groups[0].Files[1].Path }) >= 300_000, "Ersparnis");
    Expect(box.Service.Remove([box.Item(hard, RemovalScope.PersonalFile, twin: copy)]).Removed.Count == 0, "Harter Link gilt nicht als Kopie");

    string a = box.File("Home/Documents/a.bin", content), b = box.File("Home/Documents/b.bin", content);
    var both = box.Service.Remove([box.Item(a, RemovalScope.PersonalFile, twin: b), box.Item(b, RemovalScope.PersonalFile, twin: a)]);
    Expect(both.Removed.Count == 0 && Fs.Exists(a) && Fs.Exists(b), "Nie beide Kopien");
    var item = box.Item(a, RemovalScope.PersonalFile, twin: b);
    var other = content.ToArray(); other[100_000] ^= 1; File.WriteAllBytes(b, other);
    Expect(box.Service.Remove([item]).Removed.Count == 0 && Fs.Exists(a), "Zwilling verändert: nichts entfernt");
    File.WriteAllBytes(b, content);
    Expect(box.Service.Remove([item]).Removed.Count == 1 && Fs.Exists(b), "Identisch: nur eine entfernt");
});

Section("Programme und Reste", box =>
{
    var app = box.App("Notizblock", maker: "Beispiel Software GmbH");
    box.App("Notizblock Beta", maker: "Beispiel Software GmbH"); box.App("Werkzeug", forAll: true); box.App("Microsoft Edge"); box.App("Abu Cleaner");
    box.Registry.Set(AppScanner.Lists[0].Sub("Update"), "DisplayName", new RegistryData(Text: "Notizblock Update")); // ohne Deinstallation
    foreach (var path in new[] { "Roaming/Notizblock/daten", "Local/Notizblock/a", "Roaming/Notizblock Pro/daten", "Roaming/Notizblock Beta/a", "Local/Microsoft/Notizblock/a", "Local/Beispiel Software/Notizblock/a", "Local/Beispiel Software/Anderes/a" }) box.File("Home/AppData/" + path);
    ShortcutTarget.Write(Path.Combine(box.Places.StartMenu, "Notizblock.lnk"), Path.Combine(app.Folder!, "Notizblock.exe"));
    ShortcutTarget.Write(Path.Combine(box.Places.StartMenu, "Fremd.lnk"), box.At("Program Files/Werkzeug/Werkzeug.exe"));
    var scanner = new AppScanner(box.Places, box.Registry); var apps = scanner.Installed();
    Expect(apps.Select(found => found.Name).SequenceEqual(["Notizblock", "Notizblock Beta", "Werkzeug"]), $"Programme ohne Windows-Teile: {List(apps.Select(found => found.Name))}");
    app = apps[0];
    Expect(apps[2].NeedsAdmin && !app.NeedsAdmin && app.Folder is not null, "Für alle oder nur für dich");
    var rest = scanner.Leftovers(app, apps);
    Expect(rest.Select(item => Where(box, item.Path)).ToHashSet().SetEquals(["Notizblock", "Beispiel Software/Notizblock", "Microsoft/Windows/Start Menu/Programs/Notizblock.lnk"]) && rest.Count == 4, $"Reste: {List(rest.Select(item => Where(box, item.Path)))}");
    Expect(rest.Where(item => item.IsSafeDefault).All(item => item.Path.EndsWith(".lnk")), "Vorausgewählt ist nur die Verknüpfung");
    var report = box.Service.Remove([.. rest.Select(item => box.Item(item.Path, RemovalScope.Leftover)), Box.Item(app)]);
    Expect(report.Removed.Count == 5 && report.Failed.Count == 0 && report.Removed[0].Kind == HistoryKind.Program && !report.Removed[0].CanRestore, $"Deinstallation zuerst: {List(report.Failed.Select(failure => failure.Message.Text))}");
    Expect(!scanner.IsInstalled(app) && Fs.Exists(box.At("Home/AppData/Roaming/Notizblock Pro")), "Nachbarn bleiben");

    box.App("Notizblock", "Eins"); box.App("Notizblock", "Zwei", folder: box.At("Program Files/Alt/Notizblock")); box.File("Home/AppData/Roaming/Notizblock/daten");
    var twice = scanner.Installed();
    Expect(scanner.Leftovers(twice.First(found => found.Entry.Key.EndsWith("Eins")), twice).Count == 0, "Zweite Installation schützt Daten");
    foreach (var (full, plain) in new[] { ("Notepad++ (64-bit x64)", "Notepad++"), ("VLC media player 3.0.20", "VLC media player"), ("7-Zip 24.08 (x64)", "7-Zip"), ("Audacity version 3.5.1", "Audacity"), ("Office 365", "Office 365") }) Expect(AppScanner.Plain(full) == plain, $"Name ohne Fassung: {AppScanner.Plain(full)}");
});

Section("Bleibt das Programm installiert, bleiben auch seine Dateien", box =>
{
    var app = box.App("Notizblock"); var data = box.Folder("Home/AppData/Roaming/Notizblock/daten");
    var service = new RemovalService(box.Policy, new FolderTrasher(box.Places.DemoBin!), box.History, box.Registry, new Cancelled());
    var report = service.Remove([box.Item(data, RemovalScope.Leftover), Box.Item(app)]);
    Expect(report.Removed.Count == 0 && Fs.Exists(data) && report.Failed.Count == 2, "Nichts entfernt");
});

Section("Autostart verständlich erklärt", box =>
{
    var app = box.App("Notizblock"); box.App("Rechenheft");
    var run = new RegistryPlace(Hive.User, StartupScanner.Run);
    box.Registry.Set(run, "Weg", new RegistryData(Text: box.At("Program Files/weg/dienst.exe") + " /start"));
    box.Registry.Set(run, "Notizblock Updater", new RegistryData(Text: $"\"{Path.Combine(app.Folder!, "Notizblock.exe")}\" --update"));
    box.Registry.Set(run with { Hive = Hive.Machine }, "Treiber", new RegistryData(Text: box.At("Program Files/weg/treiber.exe")));
    ShortcutTarget.Write(Path.Combine(box.Places.Startup, "Altes Radio.lnk"), box.At("Program Files/weg/radio.exe"));
    var scanner = new StartupScanner(box.Places, box.Registry); var apps = new AppScanner(box.Places, box.Registry).Installed();
    var items = scanner.Scan(apps);
    Expect(items.Count == 4 && items.Take(3).All(item => item.ProgramMissing), $"Verwaiste zuerst: {List(items.Select(item => item.Owner))}");
    Expect(items.Count(item => item.CanRemove) == 2 && items.Single(item => item.Label == "Treiber") is { CanRemove: false, CanPause: false }, "Was für alle gilt, bleibt unangetastet");
    var updater = items[3];
    Expect(updater.Owner == "Notizblock" && updater.Purpose.Text.Contains("Updates") && updater.CanPause && !updater.IsPaused, $"Erklärung: {updater.Owner}, {updater.Purpose}");
    scanner.Pause(updater, true); Expect(scanner.Scan(apps)[3].IsPaused, "Angehalten");
    scanner.Pause(updater, false); Expect(!scanner.Scan(apps)[3].IsPaused, "Wieder an");
    var link = items.Single(item => item.File is not null); var orphan = GuidedScanner.Orphan(link)!;
    Expect(link.Owner == "Altes Radio" && box.Service.Remove([orphan]).Removed.Count == 1 && !Fs.Exists(link.File!), "Verwaiste Verknüpfung entfernt");
    var dead = GuidedScanner.Orphan(items.Single(item => item.Label == "Weg"))!;
    box.File("Program Files/weg/dienst.exe");
    Expect(box.Service.Remove([dead]).Removed.Count == 0 && box.Registry.Values(run)!.ContainsKey("Weg"), "Programm wieder da: Eintrag bleibt");
    Expect(StartupScanner.IsOff(new RegistryData(Bytes: [3, 0])) && !StartupScanner.IsOff(new RegistryData(Bytes: [2, 0])) && !StartupScanner.IsOff(new RegistryData(Bytes: [6])) && !StartupScanner.IsOff(null), "Schalter wie im Task-Manager");
});

Section("Befehlszeilen", box =>
{
    var program = box.File("Program Files/Mein Tool/start.exe");
    Expect(CommandLines.Parse($"\"{program}\" -a \"b c\"") is { } quoted && quoted.Program == program && quoted.Arguments == "-a \"b c\"", "Mit Anführungszeichen");
    Expect(CommandLines.Parse($"{program} -a")?.Program == program, "Leerzeichen im Pfad ohne Anführungszeichen");
    Expect(CommandLines.Parse("MsiExec.exe /X{1}") is { Program: "MsiExec.exe", Arguments: "/X{1}" } && CommandLines.Parse("") is null && CommandLines.Parse("\"kaputt") is null, "Einfache und kaputte Zeilen");
    Expect(!CommandLines.IsMissing("dienst.exe") && !CommandLines.IsMissing(@"Q:\weg\x.exe") && CommandLines.IsMissing(box.At("Program Files/weg.exe")), "Fehlt nur, wenn das sicher ist");
    var link = box.At("Home/Documents/x.lnk"); ShortcutTarget.Write(link, @"C:\Programme\Größe – test\x.exe");
    Expect(ShortcutTarget.Read(link) == @"C:\Programme\Größe – test\x.exe" && ShortcutTarget.Read(program) is null, "Verknüpfung gelesen");
    Expect(CommandRunner.Run(isWindows ? [Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c", "echo", "hallo"] : ["/bin/echo", "hallo"]) == "hallo", "Befehl läuft");
    try { CommandRunner.Run(isWindows ? [Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c", "exit", "3"] : ["/usr/bin/false"]); Expect(false, "Fehler wird gemeldet"); } catch (CommandFailure) { Expect(true, ""); }
});

Section("Messen zählt harte Links einmal", box =>
{
    var a = box.File("Home/Documents/a.bin", Box.Bytes(500_000, 1)); Box.HardLink(box.At("Home/Documents/b.bin"), a);
    var size = Walker.Size(box.Places.Documents);
    Expect(size.Files == 1 && size.Bytes is >= 500_000 and < 700_000, $"Größe {size.Bytes}");
    foreach (var (name, listed) in Fs.List(box.Places.Documents)!)
        Expect(FileStamp.Of(listed) == FileStamp.Of(Path.Combine(box.Places.Documents, name)), "Liste und Einzelabfrage liefern dieselbe Kennung");
    Expect(Fs.Canonical(Path.Combine(box.Places.Documents, ".", "A.BIN")) is null == !isWindows || Fs.Same(Fs.Canonical(Path.Combine(box.Places.Documents, "A.BIN")), a), "Schreibweise wird erkannt");
});

Section("Lange Pfade und besondere Namen", box =>
{
    var folder = box.Places.Documents;
    for (var level = 0; level < 9; level++) folder = Path.Combine(folder, new string((char)('a' + level), 40));
    Directory.CreateDirectory(folder);
    var path = Path.Combine(folder, "Übergröße 日本 & 'x' #1.txt"); File.WriteAllText(path, "lang");
    Expect(path.Length > 300 && Fs.Stat(path) is not null && Fs.Canonical(path) is { } real && Fs.Same(real, path), "Über 260 Zeichen gefunden");
    var report = box.Service.Remove([box.Item(path, RemovalScope.PersonalFile)]);
    Expect(report.Removed.Count == 1, $"Entfernt: {List(report.Failed.Select(failure => failure.Message.Text))}");
    if (report.Removed.Count == 1) { box.Service.Restore(report.Removed[0]); Expect(File.ReadAllText(path) == "lang", "Zurückgelegt"); }
});

Section("Systemwerte", _ =>
{
    Expect(Math.Abs(new CpuTicks(170, 300).ShareSince(new CpuTicks(100, 200)) ?? 0) is > 0.299 and < 0.301, "Anteil stimmt");
    Expect(new CpuTicks(1, 1).ShareSince(new CpuTicks(1, 1)) is null, "Ohne Unterschied kein Wert");
    NetworkCounters before = new(new Dictionary<ulong, (ulong, ulong)> { [1] = (1000, 500), [2] = (9000, 9000) }), after = new(new Dictionary<ulong, (ulong, ulong)> { [1] = (5000, 1500), [2] = (10, 10), [3] = (7_000_000, 1) });
    Expect(after.RateSince(before, 2) == new NetworkRate(2000, 500), "Neue und zurückgesetzte Anschlüsse zählen nicht");
    Expect(after.RateSince(before, 0) is null, "Keine Rate ohne Zeit");
    Expect(new MemoryReport(500, 900).Freed == 0, "Mehr belegt als vorher zeigt nie einen Gewinn");
    Expect(!new MemoryReport(1_050_000_000, 1_000_000_000).IsNoticeable && new MemoryReport(900_000_000, 100_000_000).IsNoticeable, "Rauschen gilt nicht als Erfolg");
    var trimmed = false;
    Expect(new MemoryRelief { Settle = TimeSpan.Zero, Read = () => new(95, 100), Trim = _ => trimmed = true }.Run() is { WasUnderPressure: true } && !trimmed, "Bei knappem Speicher wird nichts versucht");
    if (!isWindows) return;
    Expect(SystemReader.Memory() is { Used: > 0 } memory && memory.Used <= memory.Total, "RAM plausibel");
    var cpu = SystemReader.Cpu(); Thread.Sleep(400);
    Expect(cpu is { } old && SystemReader.Cpu()?.ShareSince(old) is >= 0 and <= 1, "CPU lesbar");
    Expect(SystemReader.Network() is not null, "Netzwerk lesbar");
    Console.WriteLine($"  Netzwerkanschlüsse: {SystemReader.Network()?.Links.Count}, Akku: {(SystemReader.Battery() is { } battery ? battery.Percent + " %" : "keiner")}");
    Expect(SystemReader.Battery() is not { } level || level.Percent is >= 0 and <= 100, "Akku plausibel");
    Expect(SystemReader.PathOf(Environment.ProcessId) is { } own && own.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), "Eigener Programmpfad");
    Expect(new MemoryRelief { Settle = TimeSpan.FromMilliseconds(100) }.Run() is not null, "Speicher freigeben misst zweimal");
});

Section("Netzwerktest", _ =>
{
    NetworkGrade Grade(double down, double up) => new NetworkReport(down * 1e6, up * 1e6).Grade;
    Expect(Grade(100, 10) == NetworkGrade.Strong && Grade(99, 10) == NetworkGrade.Good && Grade(25, 3) == NetworkGrade.Good && Grade(24, 3) == NetworkGrade.Fair && Grade(6, 1) == NetworkGrade.Fair && Grade(5.9, 1) == NetworkGrade.Weak && Grade(500, .5) == NetworkGrade.Weak, "Urteil an den Grenzen wie auf dem Mac");
    Expect(new NetworkReport(180e6, 2e6).IsHeldBackByUpload && !new NetworkReport(30e6, 30e6).IsHeldBackByUpload, "Upload als Bremse erkannt");
    Expect(new[] { -60, -70, -80, -81 }.Select(signal => new NetworkReport(1, 1, null, signal).SignalGrade).SequenceEqual([NetworkGrade.Strong, NetworkGrade.Good, NetworkGrade.Fair, NetworkGrade.Weak]) && new NetworkReport(1, 1).SignalGrade is null, "Empfang eingestuft, ohne Wert nichts geraten");
    Expect(NetworkFacts.IsCostly(2) && NetworkFacts.IsCostly(4) && NetworkFacts.IsCostly(0x40001) && !NetworkFacts.IsCostly(1) && !NetworkFacts.IsCostly(0), "Hotspot erkannt");

    static NetworkTest Against(Uri server, bool isOnline = true, double silence = 3, double patience = 10) => new() { Sites = [new(server, "/small", "/large", "/slurp")], Length = TimeSpan.FromSeconds(2.6), Warmup = TimeSpan.FromSeconds(.9), Patience = TimeSpan.FromSeconds(patience), Silence = TimeSpan.FromSeconds(silence), IsOnline = () => isOnline };
    static NetworkFailure? Failure(NetworkTest test) { try { test.Run().GetAwaiter().GetResult(); return null; } catch (NetworkProblem problem) { return problem.Failure; } }
    // Eigener Server auf diesem Rechner mit bekannter Geschwindigkeit
    Parallel.Invoke(
        () => { using var server = new SpeedServer(80e6, 24e6); var report = Against(server.Address).Run().GetAwaiter().GetResult(); Expect(report.Down is > 70e6 and < 90e6 && report.Up is > 20e6 and < 28e6 && report.Delay is >= 0 and < 200, $"80/24 Mbit/s richtig gemessen: {report}"); },
        () => { using var server = new SpeedServer(3e6, 1.2e6); var report = Against(server.Address).Run().GetAwaiter().GetResult(); Expect(report.Down is > 2.4e6 and < 3.6e6 && report.Up is > .8e6 and < 1.6e6 && report.Grade == NetworkGrade.Weak, $"Langsame Leitung richtig gemessen: {report}"); },
        () => { using var server = new SpeedServer(20e6, .3e6); var report = Against(server.Address).Run().GetAwaiter().GetResult(); Expect(report.Up is > .1e6 and < .6e6, $"Sehr langsamer Upload richtig gemessen: {report}"); },
        () => { using var server = new SpeedServer(80e6, 24e6, SpeedServer.Mood.Refuses); Expect(Failure(Against(server.Address)) == NetworkFailure.Busy, "Server nimmt keine weiteren Tests an"); },
        () => { using var server = new SpeedServer(80e6, 24e6, SpeedServer.Mood.RefusesUpload); Expect(Failure(Against(server.Address)) is NetworkFailure.Failed or NetworkFailure.Busy, "Abgelehnter Upload zeigt keine halben Werte"); },
        () => { using var server = new SpeedServer(80e6, 24e6, SpeedServer.Mood.Silent); Expect(Failure(Against(server.Address, patience: 1.5)) == NetworkFailure.Unreachable, "Stummer Server"); },
        () => { using var server = new SpeedServer(80e6, 24e6, SpeedServer.Mood.Redirects); Expect(Failure(Against(server.Address)) == NetworkFailure.Unreachable, "Anmeldeseite im Hotel ist kein Internet"); },
        () => { using var server = new SpeedServer(80e6, 24e6, SpeedServer.Mood.StopsMidway); Expect(Failure(Against(server.Address, silence: .8)) == NetworkFailure.Unreachable, "Abriss mittendrin zeigt keine halben Werte"); },
        () =>
        {
            // Wie Windows 10 mit Apples Server: Die Verschlüsselung klappt nicht, also misst der zweite Server.
            using var plain = new SpeedServer(1, 1, SpeedServer.Mood.Closes); using var server = new SpeedServer(40e6, 12e6);
            var test = new NetworkTest { Sites = [new(new($"https://127.0.0.1:{plain.Address.Port}"), "/small", "/large", "/slurp"), new(server.Address, "/small", "/large", "/slurp")], Length = TimeSpan.FromSeconds(2.6), Warmup = TimeSpan.FromSeconds(.9), IsOnline = () => true };
            Expect(test.Run().GetAwaiter().GetResult().Down is > 35e6 and < 45e6, "Zweiter Server springt ein");
        },
        () => { Uri gone; using (var server = new SpeedServer(1, 1)) gone = server.Address; Expect(Failure(Against(gone)) == NetworkFailure.Unreachable && Failure(Against(gone, false)) == NetworkFailure.Offline, "Kein Server und keine Verbindung unterschieden"); },
        () => { using var server = new SpeedServer(80e6, 24e6); using var stop = new CancellationTokenSource(700); var clock = System.Diagnostics.Stopwatch.StartNew(); try { Against(server.Address).Run(stop.Token).GetAwaiter().GetResult(); Expect(false, "Abbrechen"); } catch (OperationCanceledException) { Expect(clock.Elapsed.TotalSeconds < 2, "Abbrechen beendet den Test sofort"); } });

    if (isWindows) Console.WriteLine($"  Verbunden: {NetworkFacts.IsOnline()}, getaktet: {NetworkFacts.IsCostly()}, echte Anschlüsse: {SystemReader.RealLinks().Count}, ohne Adresse: {NetworkFacts.Link(null)}");
    // Kostet Datenvolumen, deshalb nur auf Wunsch
    if (!args.Any(one => one.StartsWith("--netz", StringComparison.Ordinal))) { Skipped.Add("Netzwerktest übers Internet (Aufruf mit „--netz“)"); return; }
    try { // „--netz-ueber http://…“ misst über einen Umweg, etwa wenn dieses System kein TLS 1.3 kann.
        var way = Places.Argument(args, "--netz-ueber"); var standard = new NetworkTest(); var report = (way is null ? standard : new() { Sites = [standard.Sites[0] with { Server = new(way) }] }).Run().GetAwaiter().GetResult(); Console.WriteLine($"  Internet: {report}"); Expect(report is { Down: > 0, Up: > 0 }, "Test übers Internet"); }
    catch (NetworkProblem problem) { Console.WriteLine($"  Internet: {problem.Failure}, {problem.InnerException?.GetBaseException().Message}"); Expect(false, "Test übers Internet"); }
});

Section("Formate", _ =>
{
    foreach (var (bytes, text) in new (long, string)[] { (0, "0 Bytes"), (1, "1 Byte"), (1536, "2 KB"), (5_242_880, "5 MB"), (1_610_612_736, "1,5 GB"), (1_099_511_627_776, "1 TB"), (1_047_527_424, "999 MB") }) Expect(bytes.Size() == text, $"{bytes}: {bytes.Size()} statt {text}");
    Expect(0.004.Share() == "< 1 %" && 0.999.Share() == "> 99 %" && 1.0.Share() == "100 %", "Anteile zeigen nie fälschlich 0 oder 100");
    Expect(1234.Counted("Datei", "Dateien") == "1.234 Dateien" && 1.Counted("Datei", "Dateien") == "1 Datei", "Anzahl");
    Expect(new DateTime(2026, 3, 5, 9, 7, 0).Moment() == "5. März 2026 um 09:07", "Datum");
});

Section("Sprachen", box =>
{
    void In(Language language, Action body) { var before = Current; Current = language; try { body(); } finally { Current = before; } }
    Expect(Parse(null) == Language.English && Parse("fr") == Language.English && Parse("de") == Language.German && Language.German.Code() == "de", "Ohne Wahl gilt Englisch");
    var phrase = P("Two", "Zwei"); In(Language.English, () => Expect(phrase.Text == "Two" && $"{phrase}" == "Two", "Englisch")); Expect(phrase.Text == "Zwei", "Deutsch");
    In(Language.English, () =>
    {
        Expect(1_610_612_736L.Size() == "1.5 GB" && 512L.Size() == "512 bytes" && 0.34.Percent() == "34%" && 0.004.Share() == "< 1%" && 1234.Counted("file", "files") == "1,234 files", "Zahlen");
        Expect(new DateTime(2026, 3, 5, 9, 7, 0).Moment() == "March 5, 2026 at 9:07 AM" && new DateTime(2026, 3, 5, 14, 7, 0).Moment() == "March 5, 2026 at 2:07 PM", new DateTime(2026, 3, 5, 9, 7, 0).Moment());
        Expect(box.Places.Name(box.Places.Pictures) == "Pictures" && new RefusalException(Refusal.Changed).Message == new RefusalException(Refusal.Changed).Reason.English, "Orte und Fehler");
    });
    // Im Verlauf steht immer dasselbe, egal in welcher Sprache gelöscht wurde
    void At(string name) { box.File($"Home/AppData/Roaming/{name}/Cache/x", big); box.File($"Home/AppData/Roaming/{name}/Local State"); }
    List<HistoryEntry> Clean(Language language, string name)
    {
        At(name); var path = box.At($"Home/AppData/Roaming/{name}/Cache"); List<HistoryEntry> removed = [];
        In(language, () => { var report = box.Service.Remove([new RemovalItem { Path = path, Title = CleanupKind.Caches.Label(name), Bytes = 1, Scope = RemovalScope.Cleanup, Stamp = FileStamp.Of(path)! }]); removed = report.Removed; Expect(report.Failed.Count == 0, List(report.Failed.Select(one => one.Message.Text))); });
        return removed;
    }
    var first = Clean(Language.English, "Eins"); var second = Clean(Language.German, "Zwei");
    Expect(first is [{ Title: "Eins: Zwischenspeicher" }] && second is [{ Title: "Zwei: Zwischenspeicher" }], $"Gespeichert wird die deutsche Fassung wie bisher: {List(first.Concat(second).Select(entry => entry.Title))}");
    Expect(box.History.Entries.All(entry => entry.Name.English.EndsWith(": cache", StringComparison.Ordinal)), "Gezeigt wird die gewählte");
    foreach (var (german, english) in new[] { ("Playwright-Browser: Zwischenspeicher", "Playwright browsers: cache"), ("npm: Entwicklerdaten", "npm: developer files"), ("Autostart: Radio", "Login item: Radio"), ("Notizblock: Lokale Programmdaten", "Notizblock: Local app data"), ("Notizblock: Programmdaten", "Notizblock: App data"), ("Brief.pdf", "Brief.pdf") })
        Expect(Recorded.Phrase(german) is var name && name.German == german && name.English == english, $"{german}: {Recorded.Phrase(german).English}");
    foreach (var rule in CacheRules.All) Expect(Explanation.Of(new CleanupItem("/x", rule.Kind, rule.Title, rule.Id, 1, true, null, new FileStamp(1, 1, true, 0, 0))) is var about && about.What.English != about.What.German && about.Effect.English != about.Effect.German, $"Erklärung für {rule.Id} in beiden Sprachen");
    foreach (var task in Maintenance.All) Expect(task.Title.English != task.Title.German && task.Effect.English != task.Effect.German, task.Id);
    foreach (var refusal in Enum.GetValues<Refusal>()) Expect(new RefusalException(refusal).Reason is var reason && reason.English != reason.German, $"{refusal}");
});

Section("Erklärungen", box =>
{
    Expect(Explanation.App("Muster") is { IsFinal: true, Warning: not null }, "Deinstallation ist endgültig");
    Expect(Explanation.File(box.Places, box.At("Home/Documents/a.pdf"), true).Warning!.Text.Contains("allen deinen Geräten"), "OneDrive wird benannt");
    box.File("Home/AppData/Roaming/Muster/Cache/gross.db", new byte[90_000]); box.File("Home/AppData/Roaming/Muster/Cache/klein.db", new byte[10]);
    var peek = ContentPeek.Read(box.At("Home/AppData/Roaming/Muster/Cache"), 1);
    Expect(peek is { Others: 1, Files: 2 } && peek.Parts[0].Name == "gross.db", "Zeigt den echten Inhalt");
    foreach (var source in Directory.Exists("Core") ? Directory.GetFiles("Core", "*.cs") : []) Expect(!File.ReadAllText(source).Contains("Finder ", StringComparison.Ordinal), $"Keine Mac-Wörter in {source}");
});

Section("Demo-Daten", box =>
{
    var root = box.At("Demo"); DemoData.Create(root); DemoData.Create(root);
    var places = Places.Demo(root); var registry = new DemoRegistry(Path.Combine(root, "registrierung.json"));
    var apps = new AppScanner(places, registry).Installed();
    Expect(apps.Count == 3 && apps.All(app => app.LastUsed is not null && app.Folder is not null), $"Drei Programme mit Datum: {List(apps.Select(app => app.Name + " " + app.LastUsed))}");
    Expect(new GuidedScanner(places, registry).Scan(CleanMode.Thorough, [], true, new ScanMeter()).Groups.Count == 9, "Alle neun Bereiche gefüllt");
    Expect(new SimilarPhotoScanner(places).Scan(places.Home, new ScanMeter()).Groups.Count == 1 && new SpaceHistory(places).Samples.Count == 12, "Fotos und Verlauf");
    var foreign = box.Folder("Fremd/a.txt");
    try { DemoData.Create(foreign); Expect(false, "Fremder Ordner bleibt"); } catch (IOException) { Expect(Fs.Exists(Path.Combine(foreign, "a.txt")), "Fremder Ordner bleibt"); }
});

if (isWindows) WindowsOnly.Run();

Console.WriteLine(Failures == 0 ? $"\nAlles in Ordnung: {Passed} Prüfungen bestanden." : $"\nNicht in Ordnung: {Failures} fehlgeschlagen, {Passed} bestanden.");
foreach (var skipped in Skipped) Console.WriteLine($"Nicht geprüft: {skipped}");
if (isWindows && !args.Contains("--ohne-warten") && !Console.IsInputRedirected) { Console.WriteLine("\nEingabetaste drücken, um das Fenster zu schließen."); Console.ReadLine(); }
return Failures == 0 ? 0 : 1;

sealed class StoppingTrasher(ITrasher inner, CancellationTokenSource stop) : ITrasher
{
    private int count;
    public string Trash(string path) { if (++count == 2) stop.Cancel(); return inner.Trash(path); }
}
/// <summary>Als hätte jemand im Deinstallationsprogramm auf „Abbrechen“ geklickt.</summary>
sealed class Cancelled : IUninstaller { public void Run(InstalledApp app, CancellationToken cancel) { } }
