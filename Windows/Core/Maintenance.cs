using System.Diagnostics;

namespace AbuCleaner.Core;

public sealed record MaintenanceTask(string Id, string Title, string Purpose, string Effect, string Button, Action Run);

/// <summary>Feste Schritte ohne Administratorrechte und ohne Eingaben von außen.</summary>
public static class Maintenance
{
    private static string Tool(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);

    public static readonly IReadOnlyList<MaintenanceTask> All =
    [
        new("dns", "Internetadressen auffrischen", "Website nicht gefunden?", "Verbindungen bleiben bestehen.", "Auffrischen", () => CommandRunner.Run([Tool("ipconfig.exe"), "/flushdns"])),
        new("thumbnails", "Vorschaubilder erneuern", "Vorschaubilder fehlen oder sind falsch?", "Der Explorer startet kurz neu, die Bilder entstehen wieder.", "Erneuern", RenewThumbnails),
        new("explorer", "Explorer neu starten", "Taskleiste oder Explorer hängt?", "Offene Ordnerfenster schließen, laufende Kopiervorgänge brechen ab.", "Neu starten", () => RestartExplorer(null)),
        new("store", "Microsoft Store auffrischen", "Der Store lädt nicht?", "Apps und Käufe bleiben. Der Store öffnet sich danach.", "Auffrischen", () => CommandRunner.Run([Tool("wsreset.exe")], 90)),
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
        if (seen > 0 && gone == 0) throw new CommandFailure("Windows hat die Bilder gerade selbst benutzt. Versuch es gleich noch mal.", 0);
    }
}
