namespace AbuCleaner.Core;

public sealed record FoundFile(string Path, long Bytes, DateTime Modified, FileStamp Stamp, bool IsInCloud)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public static FoundFile Of(string path, FileFacts facts) => new(path, facts.Allocated, facts.ModifiedTime, FileStamp.Of(facts), PersonalFileFinder.IsInCloud(path));
}

/// <summary>Gemeinsame Regeln für die Suche in persönlichen Ordnern.</summary>
public sealed class PersonalFileFinder(Places places)
{
    /// <summary>
    /// Ruft <paramref name="found"/> für jede gewöhnliche, lokal vorhandene Datei auf. Verstecktes, AppData,
    /// Mediatheken und Programmordner werden als Ganzes übersprungen. Gibt zurück, wie viel sich nicht lesen ließ.
    /// </summary>
    public int Files(string root, long minimum, IReadOnlySet<string>? skipping, ScanMeter meter, Action<string, FileFacts> found, CancellationToken cancel = default)
    {
        var policy = new SafetyPolicy(places);
        policy.CheckSearchFolder(root);
        var real = Fs.Canonical(root) ?? root;
        var data = Fs.Canonical(places.AppData) ?? places.AppData;
        var pending = 0;
        var unreadable = Walker.Walk(real, entry =>
        {
            if (entry.Level > 0 && entry.IsHidden) return Step.Skip;
            if (entry.IsDirectory)
            {
                if (Fs.Same(entry.Path, data) || skipping?.Contains(entry.Name) == true) return Step.Skip;
                return entry.Level > 0 && policy.IsPackage(entry.Path, entry.Children) ? Step.Skip : Step.Proceed;
            }
            if (++pending >= 200) { meter.Add(pending, 0, System.IO.Path.GetDirectoryName(entry.Path)!); pending = 0; }
            if (!entry.Facts.IsCloudOnly && entry.Facts.Size >= minimum) found(entry.Path, entry.Facts);
            return Step.Proceed;
        }, cancel: cancel);
        meter.Add(pending, 0, real);
        cancel.ThrowIfCancellationRequested();
        return unreadable;
    }

    private static readonly string[] CloudFolders = new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }
        .Select(Environment.GetEnvironmentVariable).Where(folder => !string.IsNullOrEmpty(folder)).Select(folder => folder!).Distinct(Fs.PathComparer).ToArray();

    /// <summary>Liegt in OneDrive: Entfernen wirkt auf allen Geräten.</summary>
    public static bool IsInCloud(string path) => CloudFolders.Any(folder => Fs.Relative(path, folder) is not null);
}
