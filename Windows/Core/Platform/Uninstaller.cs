using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AbuCleaner.Core;

/// <summary>Startet das Deinstallationsprogramm des Herstellers. Es fragt selbst nach und zeigt eigene Fenster.</summary>
public sealed unsafe partial class WindowsUninstaller(IRegistry registry) : IUninstaller
{
    public void Run(InstalledApp app, CancellationToken cancel)
    {
        if (CommandLines.Parse(app.Uninstall) is not { } command) throw new ReportedException(P("No uninstaller is registered for this app.", "Für dieses Programm ist kein Deinstallationsprogramm eingetragen."));
        if (CommandLines.IsMissing(command.Program)) throw new ReportedException(P("The uninstaller is missing. Remove the app in Windows Settings.", "Das Deinstallationsprogramm fehlt. Entferne das Programm über die Windows-Einstellungen."));
        var arguments = command.Arguments;
        // Bei MSI-Paketen steht hier oft „ändern“ (/I) statt „entfernen“ (/X).
        if (Path.GetFileNameWithoutExtension(command.Program).Equals("msiexec", StringComparison.OrdinalIgnoreCase)) arguments = arguments.Replace("/I{", "/X{", StringComparison.OrdinalIgnoreCase);
        Process? process;
        try { process = Process.Start(new ProcessStartInfo(command.Program, arguments) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(command.Program) is { Length: > 0 } folder && Directory.Exists(folder) ? folder : "" }); }
        // 1223: Die Frage nach Administratorrechten wurde abgelehnt.
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223) { throw new ReportedException(P("The request for administrator rights was declined. Nothing was removed.", "Die Frage nach Administratorrechten wurde abgelehnt. Es wurde nichts entfernt.")); }
        if (process is null) return;
        using (process)
        {
            // Viele Deinstallationsprogramme starten sich aus einem anderen Ordner neu. Gewartet wird auf die ganze Familie.
            var family = new HashSet<int> { process.Id };
            for (var quiet = 0; quiet < 6;)
            {
                cancel.ThrowIfCancellationRequested();
                Thread.Sleep(500);
                var alive = Parents();
                foreach (var _ in new int[3]) foreach (var (id, parent) in alive) if (family.Contains(parent) && id != Environment.ProcessId) family.Add(id);
                quiet = alive.Keys.Any(family.Contains) ? 0 : quiet + 1;
                if (quiet > 0 && registry.Values(app.Entry)?.ContainsKey("DisplayName") != true) return;
            }
        }
    }

    private static Dictionary<int, int> Parents()
    {
        var found = new Dictionary<int, int>();
        var snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == -1) return found;
        // PROCESSENTRY32W: Größe, Zähler, Kennung bei 8, Vorgänger bei 32
        var entry = stackalloc byte[568];
        *(uint*)entry = 568;
        for (var more = Process32First(snapshot, entry); more; more = Process32Next(snapshot, entry)) found[*(int*)(entry + 8)] = *(int*)(entry + 32);
        CloseHandle(snapshot);
        return found;
    }
    [LibraryImport("kernel32.dll")] private static partial nint CreateToolhelp32Snapshot(uint flags, uint id);
    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool Process32First(nint snapshot, byte* entry);
    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool Process32Next(nint snapshot, byte* entry);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint handle);
}

/// <summary>Demo und Tests: entfernt nur den künstlichen Eintrag und den künstlichen Ordner.</summary>
public sealed class DemoUninstaller(DemoRegistry registry, Places places) : IUninstaller
{
    public void Run(InstalledApp app, CancellationToken cancel)
    {
        if (!places.IsDemo) throw new InvalidOperationException();
        if (app.Folder is { } folder && Fs.Relative(folder, Path.GetDirectoryName(places.Home)!) is not null) Directory.Delete(folder, true);
        registry.DeleteKey(app.Entry);
    }
}
