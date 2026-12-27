using System.Diagnostics;

namespace AbuCleaner.Core;

public sealed record MaintenanceTask(string Id, Phrase Title, Phrase Purpose, Phrase Effect, Phrase Button, Action Run);

/// <summary>Feste Schritte ohne Administratorrechte und ohne Eingaben von außen.</summary>
public static class Maintenance
{
    private static string Tool(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);

    public static readonly IReadOnlyList<MaintenanceTask> All =
    [
        new("dns", P("Refresh internet addresses", "Internetadressen auffrischen"), P("Website not found?", "Website nicht gefunden?"), P("Your connections stay up.", "Verbindungen bleiben bestehen."), P("Refresh", "Auffrischen"), () => CommandRunner.Run([Tool("ipconfig.exe"), "/flushdns"])),
        new("thumbnails", P("Rebuild thumbnails", "Vorschaubilder erneuern"), P("Thumbnails missing or wrong?", "Vorschaubilder fehlen oder sind falsch?"), P("Explorer restarts briefly and the thumbnails are recreated.", "Der Explorer startet kurz neu, die Bilder entstehen wieder."), P("Rebuild", "Erneuern"), RenewThumbnails),
        new("explorer", P("Restart Explorer", "Explorer neu starten"), P("Taskbar or Explorer stuck?", "Taskleiste oder Explorer hängt?"), P("Open folder windows will close and any copying in progress will stop.", "Offene Ordnerfenster schließen, laufende Kopiervorgänge brechen ab."), P("Restart", "Neu starten"), () => RestartExplorer(null)),
        new("store", P("Refresh Microsoft Store", "Microsoft Store auffrischen"), P("Store won’t load?", "Der Store lädt nicht?"), P("Apps and purchases stay. The Store opens afterwards.", "Apps und Käufe bleiben. Der Store öffnet sich danach."), P("Refresh", "Auffrischen"), () => CommandRunner.Run([Tool("wsreset.exe")], 90)),
    ];

    /// <summary>Beendet nur den Explorer dieser Anmeldung. Windows startet ihn meist selbst wieder, sonst Abu Cleaner.</summary>
    private static void RestartExplorer(Action? between)
    {
        var session = Process.GetCurrentProcess().SessionId;
        List<Process> Mine() => Process.GetProcessesByName("explorer").Where(process => process.SessionId == session).ToList();
        foreach (var process in Mine()) using (process) { process.Kill(); process.WaitForExit(5000); }
        try { between?.Invoke(); }
        finally
        {
            for (var step = 0; step < 12 && Mine().Count == 0; step++) Thread.Sleep(250);
            if (Mine().Count == 0) Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = true })?.Dispose();
        }
    }

    /// <summary>Entfernt nur die Bilddatenbanken, die der Explorer selbst führt („thumbcache_….db“).</summary>
    private static void RenewThumbnails()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Explorer");
        int seen = 0, gone = 0;
        RestartExplorer(() =>
        {
            foreach (var file in Directory.Exists(folder) ? Directory.GetFiles(folder, "thumbcache_*.db") : [])
            {
                seen++;
                // Der Explorer ist manchmal schneller wieder da. Dann bleibt diese Datei einfach.
                for (var attempt = 0; attempt < 4; attempt++)
                    try { File.Delete(file); gone++; break; } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Thread.Sleep(60); }
            }
        });
        if (seen > 0 && gone == 0) throw new CommandFailure(P("Windows was using the thumbnails itself. Try again in a moment.", "Windows hat die Bilder gerade selbst benutzt. Versuch es gleich noch mal."), 0);
    }
}
