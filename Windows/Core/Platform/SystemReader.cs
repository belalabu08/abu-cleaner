using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AbuCleaner.Core;

public readonly record struct MemoryReading(long Used, long Total) { public double Share => Total > 0 ? Used / (double)Total : 0; }
public readonly record struct NetworkRate(double Down, double Up);
/// <param name="MinutesLeft">Restlaufzeit laut Windows. <c>null</c>, solange Windows noch rechnet.</param>
public readonly record struct BatteryReading(int Percent, bool IsCharging, bool IsPluggedIn, int? MinutesLeft);

/// <summary>Zählerstände seit dem Start. Aussagekräftig ist nur der Unterschied zweier Stände.</summary>
public readonly record struct CpuTicks(ulong Idle, ulong All)
{
    public double? ShareSince(CpuTicks old) => All > old.All && Idle >= old.Idle ? Math.Clamp(1 - (Idle - old.Idle) / (double)(All - old.All), 0, 1) : null;
}

public sealed record NetworkCounters(IReadOnlyDictionary<ulong, (ulong Received, ulong Sent)> Links)
{
    public NetworkRate? RateSince(NetworkCounters old, double seconds)
    {
        if (seconds <= 0) return null;
        double down = 0, up = 0;
        foreach (var (id, now) in Links)
        {
            // Neu verbundene oder zurückgesetzte Anschlüsse zählen erst ab dem nächsten Mal.
            if (!old.Links.TryGetValue(id, out var before) || now.Received < before.Received || now.Sent < before.Sent) continue;
            down += now.Received - before.Received; up += now.Sent - before.Sent;
        }
        return new(down / seconds, up / seconds);
    }
}

/// <summary>Ein Programm mit Fenster und der Speicher aller seiner Prozesse.</summary>
public sealed record MemoryApp(int Id, string Name, string Path, long Bytes);

/// <summary>Liest einzelne Werte über dokumentierte Schnittstellen. Gibt <c>null</c> zurück, wenn Windows keinen Wert liefert.</summary>
public static unsafe partial class SystemReader
{
    public static CpuTicks? Cpu()
    {
        if (!OperatingSystem.IsWindows()) return null;
        // Die Zeit des Kerns enthält den Leerlauf schon.
        return GetSystemTimes(out var idle, out var kernel, out var user) ? new((ulong)idle, (ulong)(kernel + user)) : null;
    }

    /// <summary>Belegt ist, was Windows nicht sofort hergeben kann. Zwischengespeicherte Dateien zählen nicht mit, genau wie im Task-Manager.</summary>
    public static MemoryReading? Memory()
    {
        if (!OperatingSystem.IsWindows()) return Preview;
        var status = new MemoryStatus { Length = (uint)sizeof(MemoryStatus) };
        return GlobalMemoryStatusEx(ref status) ? new((long)(status.TotalPhysical - status.AvailablePhysical), (long)status.TotalPhysical) : null;
    }
    /// <summary>Nur für Bilder der Oberfläche auf anderen Systemen.</summary>
    public static MemoryReading? Preview { get; set; }

    /// <summary>Nur echte Netzwerkanschlüsse. VPN und virtuelle Netze laufen darüber und würden sonst doppelt zählen.</summary>
    public static NetworkCounters? Network()
    {
        if (!OperatingSystem.IsWindows() || GetIfTable2(out var table) != 0) return null;
        try
        {
            const int row = 1352;
            var links = new Dictionary<ulong, (ulong, ulong)>();
            var count = *(uint*)table;
            for (uint i = 0; i < count; i++)
            {
                var link = (byte*)table + 8 + i * row;
                var type = *(uint*)(link + 1128);
                // 6: Kabel, 71: WLAN. Erstes Bit: echtes Gerät, zweites: nur ein Filter darüber.
                if (type is not (6 or 71) || (*(link + 1152) & 3) != 1) continue;
                links[*(ulong*)link] = (*(ulong*)(link + 1208), *(ulong*)(link + 1280));
            }
            return new(links);
        }
        finally { FreeMibTable(table); }
    }

    /// <summary>Kennungen der echten Geräte, also ohne VPN und virtuelle Netze.</summary>
    internal static HashSet<Guid> RealLinks()
    {
        var found = new HashSet<Guid>();
        if (!OperatingSystem.IsWindows() || GetIfTable2(out var table) != 0) return found;
        try { for (uint i = 0; i < *(uint*)table; i++) { var link = (byte*)table + 8 + i * 1352; if ((*(link + 1152) & 1) != 0) found.Add(*(Guid*)(link + 12)); } return found; }
        finally { FreeMibTable(table); }
    }

    /// <summary><c>null</c> auf PCs ohne Akku.</summary>
    public static BatteryReading? Battery()
    {
        if (!OperatingSystem.IsWindows() || !GetSystemPowerStatus(out var power) || (power.Flag & 128) != 0 || power.Percent > 100) return null;
        var charging = (power.Flag & 8) != 0 && power.Flag != 255;
        var plugged = power.Line == 1;
        return new(power.Percent, charging, plugged, !plugged && power.SecondsLeft is not uint.MaxValue and > 0 ? (int)(power.SecondsLeft / 60) : null);
    }

    /// <summary>Alle Programme dieses Benutzers, auch die ohne Fenster. Damit bleiben ihre Ordner liegen.</summary>
    public static List<RunningApp> Running()
    {
        var list = new List<RunningApp>();
        if (!OperatingSystem.IsWindows()) return list;
        var session = Process.GetCurrentProcess().SessionId;
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                try { if (process.Id <= 4 || process.SessionId != session || process.Id == Environment.ProcessId) continue; } catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { continue; }
                var path = PathOf(process.Id);
                if (list.Any(known => known.Process.Equals(process.ProcessName, StringComparison.OrdinalIgnoreCase) && Fs.Same(known.Path ?? "", path ?? ""))) continue;
                list.Add(new(process.ProcessName, NameOf(path) ?? process.ProcessName, path));
            }
        return list;
    }

    private static readonly Dictionary<string, string?> Names = new(Fs.PathComparer);
    private static string? NameOf(string? path)
    {
        if (path is null) return null;
        lock (Names)
        {
            if (Names.TryGetValue(path, out var known)) return known;
            string? name = null;
            try { name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim(); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return Names[path] = string.IsNullOrEmpty(name) ? null : name;
        }
    }

    public static string? PathOf(int id)
    {
        var handle = OpenProcess(0x1000, false, id);
        if (handle == 0) return null;
        try
        {
            var buffer = stackalloc char[1024];
            var length = 1024u;
            return QueryFullProcessImageName(handle, 0, buffer, ref length) ? new string(buffer, 0, (int)length) : null;
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>Programme mit sichtbarem Fenster, größte zuerst. Hilfsprozesse aus demselben Ordner zählen mit.</summary>
    public static List<MemoryApp> AppsInMemory(int limit = 6)
    {
        if (!OperatingSystem.IsWindows()) return [];
        var windows = VisibleWindows();
        var all = new List<(int Id, string Path, long Bytes)>();
        foreach (var process in Process.GetProcesses())
            using (process) if (PathOf(process.Id) is { } path && PrivateMemory(process.Id) is var bytes and > 0) all.Add((process.Id, path, bytes));
        var apps = new List<MemoryApp>();
        foreach (var owner in all.Where(process => windows.ContainsKey(process.Id)).DistinctBy(process => process.Path, Fs.PathComparer))
        {
            if (owner.Id == Environment.ProcessId || Path.GetFileName(owner.Path).ToLowerInvariant() is "explorer.exe" or "applicationframehost.exe" or "textinputhost.exe" or "systemsettings.exe" or "taskmgr.exe") continue;
            var folder = Path.GetDirectoryName(owner.Path)!;
            var own = !folder.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase);
            var bytes = all.Where(process => Fs.Same(process.Path, owner.Path) || own && Fs.Relative(process.Path, folder) is not null).Sum(process => process.Bytes);
            apps.Add(new(owner.Id, NameOf(owner.Path) ?? Path.GetFileNameWithoutExtension(owner.Path), owner.Path, bytes));
        }
        return apps.OrderByDescending(app => app.Bytes).Take(limit).ToList();
    }

    /// <summary>Speicher, der nur diesem Prozess gehört, so wie ihn der Task-Manager zeigt. Ältere Windows-Fassungen kennen nur den gesamten Arbeitsbereich.</summary>
    private static long PrivateMemory(int id)
    {
        var handle = OpenProcess(0x1000, false, id);
        if (handle == 0) return 0;
        try
        {
            var data = stackalloc ulong[12];
            *(uint*)data = 96;
            if (GetProcessMemoryInfo(handle, data, 96) && data[10] > 0) return (long)data[10];
            *(uint*)data = 72;
            return GetProcessMemoryInfo(handle, data, 72) ? (long)data[2] : 0;
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>Hauptfenster je Prozess: sichtbar, mit Titel, kein Werkzeugfenster und nicht von Windows verborgen.</summary>
    public static Dictionary<int, List<nint>> VisibleWindows()
    {
        var found = new Dictionary<int, List<nint>>();
        var handle = GCHandle.Alloc(found);
        try { EnumWindows(&Take, GCHandle.ToIntPtr(handle)); } finally { handle.Free(); }
        return found;

        [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
        static int Take(nint window, nint state)
        {
            int hidden = 0;
            if (!IsWindowVisible(window) || GetWindow(window, 4) != 0 || GetWindowTextLength(window) == 0 || (GetWindowLong(window, -20) & 0x80) != 0) return 1;
            if (DwmGetWindowAttribute(window, 14, &hidden, 4) == 0 && hidden != 0) return 1;
            GetWindowThreadProcessId(window, out var id);
            var list = (Dictionary<int, List<nint>>)GCHandle.FromIntPtr(state).Target!;
            if (!list.TryGetValue(id, out var windows)) list[id] = windows = [];
            windows.Add(window);
            return 1;
        }
    }

    /// <summary>Bittet ein Programm wie über das ✕, sich zu schließen. Bei Ungesichertem fragt es selbst nach.</summary>
    public static bool AskToClose(MemoryApp app)
    {
        if (!Fs.Same(PathOf(app.Id), app.Path) || !VisibleWindows().TryGetValue(app.Id, out var windows)) return false;
        foreach (var window in windows) PostMessage(window, 0x0010, 0, 0);
        return true;
    }
    public static bool IsRunning(MemoryApp app) => Fs.Same(PathOf(app.Id), app.Path);
    public static void BringToFront(MemoryApp app) { if (VisibleWindows().TryGetValue(app.Id, out var windows)) SetForegroundWindow(windows[0]); }

    /// <summary>Bittet Windows, jedem eigenen Programm den gerade unbenutzten Speicher abzunehmen. Es wird nichts beendet.</summary>
    internal static int TrimAll(CancellationToken cancel)
    {
        var count = 0;
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                cancel.ThrowIfCancellationRequested();
                // 0x1100: Kontingent setzen und Grunddaten lesen. Ohne Rechte bleibt der Prozess einfach, wie er ist.
                var handle = OpenProcess(0x1100, false, process.Id);
                if (handle == 0) continue;
                if (SetProcessWorkingSetSize(handle, -1, -1)) count++;
                CloseHandle(handle);
            }
        return count;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus { public uint Length, Load; public ulong TotalPhysical, AvailablePhysical, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, Extended; }
    [StructLayout(LayoutKind.Sequential)] private struct PowerStatus { public byte Line, Flag, Percent, Saver; public uint SecondsLeft, SecondsFull; }

    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetSystemTimes(out long idle, out long kernel, out long user);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetSystemPowerStatus(out PowerStatus status);
    [LibraryImport("iphlpapi.dll")] private static partial uint GetIfTable2(out nint table);
    [LibraryImport("iphlpapi.dll")] private static partial void FreeMibTable(nint table);
    [LibraryImport("kernel32.dll")] private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint handle);
    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool QueryFullProcessImageName(nint process, uint flags, char* name, ref uint length);
    [LibraryImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetProcessMemoryInfo(nint process, void* data, uint size);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetProcessWorkingSetSize(nint process, nint minimum, nint maximum);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> each, nint state);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindowVisible(nint window);
    [LibraryImport("user32.dll")] private static partial nint GetWindow(nint window, uint kind);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextLengthW")] private static partial int GetWindowTextLength(nint window);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")] private static partial int GetWindowLong(nint window, int index);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint window, out int id);
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool PostMessage(nint window, uint message, nint first, nint second);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetForegroundWindow(nint window);
    [LibraryImport("dwmapi.dll")] private static partial int DwmGetWindowAttribute(nint window, uint kind, void* value, uint size);
}
