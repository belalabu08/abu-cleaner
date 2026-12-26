using System.Runtime.InteropServices;
using AbuCleaner.Core;
using static AbuCleaner.Tests.Check;

namespace AbuCleaner.Tests;

/// <summary>Was sich nur unter Windows prüfen lässt: echte Registrierung, echter Papierkorb, echte Programmliste.</summary>
static partial class WindowsOnly
{
    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)] private static partial nint GetModuleHandle(string name);
    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf8)] private static partial nint GetProcAddress(nint module, string name);
    public static bool IsWine => OperatingSystem.IsWindows() && GetProcAddress(GetModuleHandle("ntdll.dll"), "wine_get_version") != 0;

    public static void Run()
    {
        Section("Registrierung: eigener Testschlüssel", _ =>
        {
            var registry = new WindowsRegistry();
            var place = new RegistryPlace(Hive.User, @"Software\Abu Cleaner Pruefung");
            try
            {
                foreach (var (name, data) in new[] { ("Text", new RegistryData(Text: "ä %TEMP%")), ("Pfad", new RegistryData(Text: "%TEMP%", Expands: true)), ("Bytes", new RegistryData(Bytes: [3, 0, 7])), ("Zahl", new RegistryData(Number: 5)) })
                { registry.Set(place, name, data); Expect(registry.Values(place)?[name].Equals(data) == true, $"{name} unverändert gelesen"); }
                registry.Delete(place, "Text"); Expect(registry.Values(place)?.ContainsKey("Text") == false, "Gelöscht");
                try { registry.Set(place with { Hive = Hive.Machine }, "x", new RegistryData(Text: "x")); Expect(false, "Schreiben für alle"); } catch (UnauthorizedAccessException) { Expect(true, ""); }
            }
            finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(place.Key, false); }
        });

        Section("Echte Orte und Listen, nur gelesen", _ =>
        {
            var places = Places.Real();
            foreach (var (name, path) in new[] { ("Benutzer", places.Home), ("Dokumente", places.Documents), ("Downloads", places.Downloads), ("Bilder", places.Pictures), ("AppData", places.Local), ("Temp", places.Temporary) }) Expect(Path.IsPathFullyQualified(path), name);
            Expect(Fs.Canonical(places.Home) is not null && VolumeInfo.Read(places) is { Total: > 0 }, "Benutzerordner und Laufwerk lesbar");
            var registry = new WindowsRegistry();
            var apps = new AppScanner(places, registry).Installed(); var startup = new StartupScanner(places, registry).Scan(apps);
            Console.WriteLine($"  Programme: {apps.Count}, mit Datum: {apps.Count(app => app.LastUsed is not null)}, Autostart: {startup.Count}, Programme mit Fenster: {SystemReader.AppsInMemory().Count}, laufend: {SystemReader.Running().Count}");
            Expect(apps.All(app => CommandLines.Parse(app.Uninstall) is not null), "Jedes Programm hat einen Deinstallationsbefehl");
            Expect(new RecycleBin(places).Folders().Count > 0, "Papierkorb-Ordner bekannt");
        });

        const string bin = "Echter Papierkorb, hin und zurück";
        if (IsWine) { Skip(bin + " (Wine hat keinen)"); return; }
        Section(bin, box =>
        {
            var service = new RemovalService(box.Policy, new SystemTrasher(new RecycleBin(Places.Real())), box.History, box.Registry, new DemoUninstaller(box.Registry, box.Places));
            var name = $"abucleaner-test-{Guid.NewGuid():N}";
            foreach (var path in new[] { box.File($"Home/Documents/{name}.txt", "Test"u8.ToArray()), box.File($"Home/Documents/{name}") })
            {
                var report = service.Remove([box.Item(path, RemovalScope.PersonalFile)]);
                Expect(report.Removed.Count == 1 && !Fs.Exists(path), $"In den Papierkorb: {string.Join(", ", report.Failed.Select(failure => failure.Message))}");
                if (report.Removed.Count == 0) continue;
                Expect(new RecycleBin(Places.Real()).Contents()?.Any(item => Fs.Same(item.Origin, path)) == true, "Taucht im Papierkorb auf");
                service.Restore(report.Removed[0]);
                Expect(Fs.Exists(path) && !Fs.Exists(report.Removed[0].TrashPath), "Zurückgelegt");
            }
            // Ein Ordner samt Inhalt, danach endgültig gelöscht: nur dieses eine Testobjekt.
            var folder = box.Folder($"Home/AppData/Roaming/{name}/logs/a.log");
            var moved = service.Remove([box.Item(folder, RemovalScope.Cleanup)]);
            Expect(moved.Removed.Count == 1, $"Ordner in den Papierkorb: {string.Join(", ", moved.Failed.Select(failure => failure.Message))}");
            var item = new RecycleBin(Places.Real()).Contents()?.FirstOrDefault(found => Fs.Same(found.Origin, folder));
            Expect(item is not null && new TrashEmptier(new RecycleBin(Places.Real())).Delete([item]).Deleted.Count == 1, "Testobjekt endgültig gelöscht");
        });
    }
}
