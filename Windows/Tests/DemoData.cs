using System.Text;
using System.Text.Json;
using AbuCleaner.Core;

namespace AbuCleaner.Tests;

/// <summary>Legt einen Ordner mit künstlichen Dateien und einer künstlichen Registrierung an. Echte Dateien bleiben unberührt.</summary>
static class DemoData
{
    public static void Create(string root)
    {
        if (Directory.Exists(root))
        {
            if (!File.Exists(Path.Combine(root, "registrierung.json"))) throw new IOException("Dieser Ordner ist keine Demo von Abu Cleaner. Es wurde nichts verändert.");
            Directory.Delete(root, true);
        }
        Directory.CreateDirectory(root);
        var places = Places.Demo(root);
        root = Path.GetDirectoryName(places.Home)!;
        var noise = new byte[1 << 20];
        void Fill(long bytes, string path, int age = 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = File.Create(path))
                for (var left = bytes; left > 0; left -= noise.Length) { Random.Shared.NextBytes(noise); file.Write(noise, 0, (int)Math.Min(left, noise.Length)); }
            if (age > 0) File.SetLastWriteTime(path, DateTime.Now.AddDays(-age));
        }
        void Copy(string from, string to) { Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.WriteAllBytes(to, File.ReadAllBytes(from)); }
        foreach (var folder in new[] { places.Desktop, places.Downloads, places.Documents, places.Pictures, places.Music, places.Videos, places.Roaming, places.LocalLow, places.Temporary, places.Startup, places.DemoBin! }) Directory.CreateDirectory(folder);

        var registry = new DemoRegistry(Path.Combine(root, "registrierung.json"));
        string programs = places.ProgramFolders[0], home = places.Home, local = places.Local, roaming = places.Roaming;
        void Program(string name, string key, string maker, long bytes, int? usedDaysAgo, bool forAll = false)
        {
            var folder = Path.Combine(programs, name);
            Fill(bytes, Path.Combine(folder, name + ".exe"));
            Fill(60_000, Path.Combine(folder, "bibliothek.dll"));
            Fill(40_000, Path.Combine(folder, "unins000.exe"));
            var place = AppScanner.Lists[forAll ? 1 : 0].Sub(key);
            void Set(string value, string text) => registry.Set(place, value, new RegistryData(Text: text));
            Set("DisplayName", name); Set("DisplayVersion", "2.4"); Set("Publisher", maker); Set("InstallLocation", folder);
            Set("DisplayIcon", Path.Combine(folder, name + ".exe")); Set("UninstallString", $"\"{Path.Combine(folder, "unins000.exe")}\"");
            if (usedDaysAgo is { } days)
            {
                var use = new byte[72];
                BitConverter.TryWriteBytes(use.AsSpan(60), DateTime.UtcNow.AddDays(-days).ToFileTimeUtc());
                registry.Set(new(Hive.User, @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count"), Turned(Path.Combine(folder, name + ".exe")), new RegistryData(Bytes: use));
            }
            Directory.CreateDirectory(places.StartMenu);
            ShortcutTarget.Write(Path.Combine(places.StartMenu, name + ".lnk"), Path.Combine(folder, name + ".exe"));
        }
        Program("Wellenfunk", "Wellenfunk", "Beispiel Audio", 24_000_000, 3);
        Program("Skizzenbuch", "Skizzenbuch_is1", "Beispiel Studio", 41_000_000, 240);
        Program("Kleine Buchhaltung", "Buchhaltung", "Beispiel Büro", 12_000_000, 30, true);

        Fill(18_000_000, Path.Combine(roaming, "Wellenfunk", "Cache", "strom.db")); File.WriteAllText(Path.Combine(roaming, "Wellenfunk", "Local State"), "{}");
        Fill(9_500_000, Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Cache", "seiten.db"));
        Fill(6_200_000, Path.Combine(local, "Mozilla", "Firefox", "Profiles", "demo.default", "cache2", "seiten.db"));
        Fill(5_000_000, Path.Combine(local, "Microsoft", "Beispiel", "geschuetzt.db"));
        Fill(2_400_000, Path.Combine(roaming, "Skizzenbuch", "logs", "verlauf.log"));
        Fill(14_000_000, Path.Combine(local, "npm-cache", "_cacache", "inhalt"));
        Fill(31_000_000, Path.Combine(places.Downloads, "Skizzenbuch-Setup.exe"), 60);
        Fill(7_000_000, Path.Combine(places.Downloads, "Urlaubsvideo.mp4.crdownload"), 30);
        Fill(420_000, Path.Combine(roaming, "Skizzenbuch", "zeichnungen.db"));
        Fill(3_000, Path.Combine(local, "Skizzenbuch", "einstellungen.json"));

        Fill(125_000_000, Path.Combine(places.Videos, "Sommerfest 2023.mov"), 700);
        Fill(62_000_000, Path.Combine(places.Documents, "Archiv alter Rechner.zip"), 1200);
        var contract = Path.Combine(places.Documents, "Verträge", "Mietvertrag.pdf");
        Fill(3_100_000, contract, 300);
        Copy(contract, Path.Combine(places.Downloads, "Mietvertrag (1).pdf"));
        Copy(contract, Path.Combine(places.Desktop, "Mietvertrag - Kopie.pdf"));
        void Photo(string name, byte[] data, int age) { var path = Path.Combine(places.Pictures, "2025", name); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, data); File.SetLastWriteTime(path, DateTime.Now.AddDays(-age)); }
        Photo("Bergsee.jpg", Scenes.Picture(11, 4800, 3200), 200);
        Photo("Bergsee klein.jpg", Scenes.Picture(11, quality: 70), 190);
        Photo("Bergsee 2.jpg", Scenes.Picture(11, 4200, 2800, 0.05f, 6), 200);
        for (ulong seed = 20; seed < 26; seed++) Photo($"Muster {seed}.jpg", Scenes.Picture(seed), 90);
        Copy(Path.Combine(places.Pictures, "2025", "Bergsee.jpg"), Path.Combine(places.Pictures, "Bergsee.jpg"));
        Fill(9_000_000, Path.Combine(places.Music, "Probe", "Aufnahme.wav"));

        var rest = Path.Combine(places.Temporary, "entpackt-83121");
        Fill(3_400_000, Path.Combine(rest, "rest.bin"), 20); Directory.SetLastWriteTime(rest, DateTime.Now.AddDays(-20));
        var trasher = new FolderTrasher(places.DemoBin!);
        foreach (var (name, bytes) in new[] { ("Alter Entwurf.pptx", 22_000_000L), ("Notizen 2019.pdf", 1_500_000L) }) { var path = Path.Combine(places.Documents, name); Fill(bytes, path); trasher.Trash(path); }

        var run = new RegistryPlace(Hive.User, StartupScanner.Run);
        registry.Set(run, "Altdienst", new RegistryData(Text: $"\"{Path.Combine(programs, "Gibt-es-nicht", "dienst.exe")}\" --start"));
        registry.Set(run, "Wellenfunk Updater", new RegistryData(Text: $"\"{Path.Combine(programs, "Wellenfunk", "Wellenfunk.exe")}\" --update"));

        // Erfundener Speicherverlauf der letzten Wochen
        long[] free = [410, 402, 398, 371, 380, 352, 349, 330, 318, 322, 296, 301];
        var samples = free.Select((value, index) => new SpaceSample(DateTime.Now.AddDays(-2 * (free.Length - index)), value * 1_000_000, 1_000_000_000)).ToList();
        Directory.CreateDirectory(places.Support);
        File.WriteAllBytes(Path.Combine(places.Support, "speicherverlauf.json"), JsonSerializer.SerializeToUtf8Bytes(samples, CoreJson.Default.ListSpaceSample));
        Console.WriteLine($"Demo-Daten: {root}");
    }

    /// <summary>Windows verdreht die Namen in dieser Liste um 13 Buchstaben.</summary>
    public static string Turned(string text) => new(text.Select(letter => letter switch
    {
        >= 'a' and <= 'z' => (char)((letter - 'a' + 13) % 26 + 'a'), >= 'A' and <= 'Z' => (char)((letter - 'A' + 13) % 26 + 'A'), _ => letter,
    }).ToArray());
}
