using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using AbuCleaner.Core;

namespace AbuCleaner.Tests;

/// <summary>Kleiner Testlauf ohne Testpaket. Alle Dateien entstehen in einem eigenen temporären Ordner.</summary>
static class Check
{
    public static int Failures, Passed;
    public static readonly List<string> Skipped = [];
    public static void Expect(bool condition, string what, [CallerLineNumber] int line = 0)
    {
        if (condition) { Interlocked.Increment(ref Passed); return; }
        Failures++;
        Console.WriteLine($"  x Zeile {line}: {what}");
    }
    public static void Refuses(Refusal refusal, string what, Action body, [CallerLineNumber] int line = 0)
    {
        try { body(); Expect(false, $"{what}: wurde erlaubt", line); }
        catch (RefusalException error) { Expect(error.Refusal == refusal, $"{what}: {error.Refusal}", line); }
    }
    public static void Section(string title, Action<Box> body)
    {
        Console.WriteLine($"- {title}");
        using var box = new Box();
        try { body(box); } catch (Exception error) { Failures++; Console.WriteLine($"  x Unerwarteter Fehler: {error}"); }
    }
    public static void Skip(string what) { Skipped.Add(what); Console.WriteLine($"  o Übersprungen: {what}"); }
}

sealed partial class Box : IDisposable
{
    public string Root { get; }
    public Places Places { get; }
    public DemoRegistry Registry { get; } = new();
    public SafetyPolicy Policy => new(Places);
    public HistoryStore History => new(Places);
    public RemovalService Service => new(Policy, new FolderTrasher(Places.DemoBin!), History, Registry, new DemoUninstaller(Registry, Places));
    public RecycleBin Bin => new(Places);
    public GuidedCleaner Cleaner => new(Places, Service, new TrashEmptier(Bin));

    public Box()
    {
        var folder = Path.Combine(Path.GetTempPath(), "abucleaner-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        Root = Fs.Canonical(folder)!;
        Places = Places.Demo(Root);
        foreach (var place in new[] { Places.Temporary, Places.Documents, Places.Downloads, Places.Roaming, Places.Startup, Places.ProgramFolders[0], Places.DemoBin! }) Directory.CreateDirectory(place);
    }
    public void Dispose() { try { Directory.Delete(Root, true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Console.WriteLine($"  Rest blieb liegen: {Root}"); } }

    /// <summary>Pfad mit „/“ geschrieben, Ergebnis passend zum System.</summary>
    public string At(string path) => Path.Combine([Root, .. path.Split('/')]);
    public string File(string path, byte[]? content = null, double age = 0)
    {
        var full = At(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllBytes(full, content ?? "x"u8.ToArray());
        if (age > 0) System.IO.File.SetLastWriteTime(full, DateTime.Now.AddDays(-age));
        return full;
    }
    public string Folder(string file) => Path.GetDirectoryName(File(file))!;

    public InstalledApp App(string name, string? key = null, string maker = "", string? folder = null, bool forAll = false)
    {
        folder ??= At($"Program Files/{name}");
        Directory.CreateDirectory(folder);
        System.IO.File.WriteAllText(Path.Combine(folder, name + ".exe"), "x");
        System.IO.File.WriteAllText(Path.Combine(folder, "unins000.exe"), "x");
        var place = AppScanner.Lists[forAll ? 1 : 0].Sub(key ?? name);
        foreach (var (value, text) in new[] { ("DisplayName", name), ("Publisher", maker), ("InstallLocation", folder), ("UninstallString", $"\"{Path.Combine(folder, "unins000.exe")}\"") })
            Registry.Set(place, value, new RegistryData(Text: text));
        return new InstalledApp { Entry = place, Name = name, Publisher = maker, Folder = folder, Uninstall = $"\"{Path.Combine(folder, "unins000.exe")}\"" };
    }
    public RemovalItem Item(string path, RemovalScope scope, string? twin = null, string? companion = null) =>
        new() { Path = path, Title = Path.GetFileName(path), Bytes = 1, Scope = scope, Stamp = FileStamp.Of(path)!, Twin = twin, Companion = companion };
    public static RemovalItem Item(InstalledApp app) => new() { Path = app.Id, Title = app.Name, Bytes = 1, Scope = RemovalScope.App, Program = app };

    public static byte[] Bytes(int count, byte seed)
    {
        var data = new byte[count];
        for (var i = 0; i < count; i++) data[i] = (byte)((byte)(i * 31) ^ (byte)(i >> 8) ^ seed);
        return data;
    }

    /// <summary>Verweis auf einen Ordner: unter Windows eine Abzweigung, dafür braucht es keine Administratorrechte.</summary>
    public static void Junction(string link, string target)
    {
        if (OperatingSystem.IsWindows()) CommandRunner.Run([Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c", "mklink", "/J", link, target]);
        else Directory.CreateSymbolicLink(link, target);
    }
    public static void HardLink(string link, string target) { if (OperatingSystem.IsWindows() ? !CreateHardLink(link, target, 0) : Link(target, link) != 0) throw new IOException("Harter Link ging nicht."); }
    [LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW", StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CreateHardLink(string link, string target, nint security);
    [LibraryImport("libc", EntryPoint = "link", StringMarshalling = StringMarshalling.Utf8)] private static partial int Link(string target, string link);

    /// <summary>Sperrt einen Ordner so, dass er sich nicht verschieben lässt.</summary>
    public static IDisposable Lock(string folder, string fileInside)
    {
        if (OperatingSystem.IsWindows()) return new FileStream(fileInside, FileMode.Open, FileAccess.Read, FileShare.None);
        var parent = Path.GetDirectoryName(folder)!;
        System.IO.File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return new Release(() => System.IO.File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
    }
    private sealed class Release(Action body) : IDisposable { public void Dispose() => body(); }

    public GuidedFindings Guided(CleanMode mode, bool developer = true) => new GuidedScanner(Places, Registry).Scan(mode, OpenApp, developer, new ScanMeter());
    public static readonly List<RunningApp> OpenApp = [new("Offen", "Offen")];
}
