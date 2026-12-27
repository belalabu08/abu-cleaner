using System.Diagnostics;
using System.Text;

namespace AbuCleaner.Core;

/// <summary>Zerlegt Befehlszeilen aus der Registrierung in Programm und Rest.</summary>
public static class CommandLines
{
    public readonly record struct Parsed(string Program, string Arguments);

    public static Parsed? Parse(string? line)
    {
        line = Environment.ExpandEnvironmentVariables(line ?? "").Trim();
        if (line.Length == 0) return null;
        if (line[0] == '"')
        {
            var end = line.IndexOf('"', 1);
            return end < 0 ? null : new(line[1..end], line[(end + 1)..].Trim());
        }
        // Ohne Anführungszeichen kann der Pfad Leerzeichen enthalten: Das erste Stück, das es wirklich gibt, ist das Programm.
        int? first = null;
        for (var index = line.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); index >= 0; index = line.IndexOf(".exe", index + 4, StringComparison.OrdinalIgnoreCase))
        {
            var end = index + 4;
            if (end < line.Length && !char.IsWhiteSpace(line[end])) continue;
            first ??= end;
            if (IsAbsolute(line[..end]) && Fs.Stat(line[..end]) is { IsDirectory: false }) return new(line[..end], line[end..].Trim());
        }
        if (first is { } found) return new(line[..found], line[found..].Trim());
        var space = line.IndexOf(' ');
        return space < 0 ? new(line, "") : new(line[..space], line[(space + 1)..].Trim());
    }

    /// <summary>Ein vollständiger Pfad wie „C:\…“. Nur bei ihm lässt sich sagen, ob ein Programm fehlt.</summary>
    public static bool IsAbsolute(string path) => path.Length > 3 && path[1] == ':' && path[2] == '\\' || !OperatingSystem.IsWindows() && path.StartsWith('/');

    /// <summary>Fehlt sicher: Der Pfad ist vollständig, das Laufwerk ist da, die Datei nicht.</summary>
    public static bool IsMissing(string? path) => path is not null && IsAbsolute(path) && Fs.Stat(path) is null && Fs.Stat(Path.GetPathRoot(path)!) is not null;
}

public sealed class CommandFailure(Phrase output, int status) : ReportedException(output.German.Length == 0 ? P($"Windows reported error code {status}.", $"Windows meldete den Fehlercode {status}.") : output);

public static class CommandRunner
{
    /// <summary>Führt einen festen Befehl ohne Fenster aus.</summary>
    public static string Run(string[] command, int seconds = 30)
    {
        var start = new ProcessStartInfo(command[0]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in command.Skip(1)) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new CommandFailure("", -1);
        var output = new StringBuilder();
        void Take(object _, DataReceivedEventArgs line) { if (line.Data is { Length: > 0 }) lock (output) output.AppendLine(line.Data); }
        process.OutputDataReceived += Take; process.ErrorDataReceived += Take;
        process.BeginOutputReadLine(); process.BeginErrorReadLine();
        if (!process.WaitForExit(seconds * 1000)) { process.Kill(true); throw new CommandFailure(P("The command took too long.", "Der Befehl hat zu lange gebraucht."), -1); }
        process.WaitForExit();
        var text = output.ToString().Trim();
        return process.ExitCode == 0 ? text : throw new CommandFailure(text, process.ExitCode);
    }
}
