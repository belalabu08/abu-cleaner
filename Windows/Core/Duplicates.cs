using System.Text.RegularExpressions;

namespace AbuCleaner.Core;

/// <param name="Keeper">Vorschlag, welche Kopie bleiben soll.</param>
public sealed record DuplicateGroup(string Id, long BytesEach, IReadOnlyList<FoundFile> Files, string Keeper)
{
    public long Savings(IReadOnlySet<string> selection) => Files.Where(file => selection.Contains(file.Path)).Sum(file => file.Bytes);
}
public sealed record DuplicateResult(IReadOnlyList<DuplicateGroup> Groups, int Unreadable);

public sealed partial class DuplicateScanner(Places places)
{
    /// <summary>Ordner aus Softwareprojekten: Kopien darin sind gewollt.</summary>
    public static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase) { "node_modules", "Pods", "DerivedData", "venv", "site-packages", "packages", "obj" };

    public DuplicateResult Scan(string root, long minimum, ScanMeter meter, CancellationToken cancel = default)
    {
        meter.Phase(P("Listing files", "Dateien erfassen"));
        var bySize = new Dictionary<long, List<(string Path, FileFacts Facts)>>();
        var seen = new HashSet<(ulong, ulong)>();
        var unreadable = new PersonalFileFinder(places).Files(root, Math.Max(1, minimum), SkippedFolders, meter, (path, facts) =>
        {
            // Harte Links sind dieselbe Datei, keine Kopie.
            if (facts.Index != 0 && !seen.Add((facts.Volume, facts.Index))) return;
            if (!bySize.TryGetValue(facts.Size, out var list)) bySize[facts.Size] = list = [];
            list.Add((path, facts));
        }, cancel);

        var candidates = bySize.Where(pair => pair.Value.Count > 1).OrderByDescending(pair => pair.Key).ToList();
        double total = candidates.Sum(pair => (double)pair.Key * pair.Value.Count), done = 0;
        meter.Update(now => now with { Phase = P("Comparing contents", "Inhalte vergleichen"), Fraction = 0 });
        var groups = new List<DuplicateGroup>();
        foreach (var (size, files) in candidates)
        {
            var alike = files.GroupBy(file =>
            {
                cancel.ThrowIfCancellationRequested();
                var hash = ContentHash.Edges(file.Path, size);
                if (hash is null) unreadable++;
                return hash;
            }).Where(group => group.Key is not null && group.Count() > 1).ToList();
            foreach (var group in alike)
                foreach (var same in group.GroupBy(file =>
                {
                    meter.Update(now => now with { Location = file.Path });
                    var hash = ContentHash.Full(file.Path, cancel);
                    if (hash is null) unreadable++;
                    return hash;
                }))
                    if (same.Key is { } key && same.Count() > 1) groups.Add(Group(key, size, same));
            done += (double)size * files.Count;
            meter.Update(now => now with { Fraction = total > 0 ? done / total : 1 });
        }
        return new(groups.OrderByDescending(group => group.BytesEach * (group.Files.Count - 1)).ToList(), unreadable);
    }

    private DuplicateGroup Group(string hash, long size, IEnumerable<(string Path, FileFacts Facts)> entries)
    {
        var files = entries.Select(entry => FoundFile.Of(entry.Path, entry.Facts)).OrderByDescending(KeepScore).ThenBy(file => file.Modified).ThenBy(file => file.Path, StringComparer.Ordinal).ToList();
        return new(hash, size, files, files[0].Path);
    }

    /// <summary>Je höher, desto eher ist es das Original.</summary>
    private int KeepScore(FoundFile file)
    {
        var score = 0;
        if (Fs.Relative(file.Path, Fs.Canonical(places.Downloads) ?? places.Downloads) is not null) score -= 2;
        if (Fs.Relative(file.Path, Fs.Canonical(places.Desktop) ?? places.Desktop) is not null) score -= 1;
        if (CopyName().IsMatch(Path.GetFileNameWithoutExtension(file.Path))) score -= 3;
        return score;
    }
    [GeneratedRegex(@"kopie|copy|\(\d+\)$| \d$", RegexOptions.IgnoreCase)] private static partial Regex CopyName();
}
