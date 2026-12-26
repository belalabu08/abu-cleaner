using System.Text.Json;

namespace AbuCleaner.Core;

public sealed record SpaceSample(DateTime Date, long Available, long Total);

/// <summary>Ein Messwert pro Tag, nur auf diesem PC gespeichert.</summary>
public sealed class SpaceHistory
{
    public const int Limit = 400;
    private readonly string file;
    private readonly Lock gate = new();
    private readonly List<SpaceSample> list;

    public SpaceHistory(Places places)
    {
        file = Path.Combine(places.Support, "speicherverlauf.json");
        try { list = File.Exists(file) ? JsonSerializer.Deserialize(File.ReadAllBytes(file), CoreJson.Default.ListSpaceSample) ?? [] : []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { list = []; }
    }
    public IReadOnlyList<SpaceSample> Samples { get { lock (gate) return list.ToList(); } }

    /// <summary>Der neueste Wert des Tages ersetzt den vorherigen.</summary>
    public void Record(VolumeInfo volume, DateTime? at = null)
    {
        var date = at ?? DateTime.Now;
        lock (gate)
        {
            if (list.Count > 0 && list[^1].Date.Date == date.Date) list.RemoveAt(list.Count - 1);
            list.Add(new(date, volume.Available, volume.Total));
            if (list.Count > Limit) list.RemoveRange(0, list.Count - Limit);
            try { SafeFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(list, CoreJson.Default.ListSpaceSample)); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Veränderung gegenüber dem ältesten Wert der letzten Tage.</summary>
    public static (long Bytes, DateTime Since)? Change(IReadOnlyList<SpaceSample> samples, int days, DateTime? now = null)
    {
        var recent = samples.Where(sample => ((now ?? DateTime.Now) - sample.Date).TotalDays <= days).ToList();
        return recent.Count < 2 ? null : (recent[^1].Available - recent[0].Available, recent[0].Date);
    }
}
