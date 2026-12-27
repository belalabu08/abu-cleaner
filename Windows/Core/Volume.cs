using System.Globalization;

namespace AbuCleaner.Core;

public enum StorageCategory { Documents, Downloads, Pictures, Media, AppData }

public static class StorageCategories
{
    public static string Title(this StorageCategory category) => category switch
    {
        StorageCategory.Documents => L("Documents & Desktop", "Dokumente & Desktop"), StorageCategory.Downloads => "Downloads", StorageCategory.Pictures => L("Pictures", "Bilder"),
        StorageCategory.Media => L("Music & videos", "Musik & Videos"), _ => L("App data", "App-Daten"),
    };
    public static string[] Folders(this StorageCategory category, Places places) => category switch
    {
        StorageCategory.Documents => [places.Documents, places.Desktop], StorageCategory.Downloads => [places.Downloads], StorageCategory.Pictures => [places.Pictures],
        StorageCategory.Media => [places.Music, places.Videos], _ => [places.AppData],
    };
}

public sealed record VolumeInfo(long Total, long Available)
{
    public long Used => Math.Max(0, Total - Available);

    /// <summary><paramref name="folder"/> ist nötig, wenn ein Ordner auf einem anderen Laufwerk liegt.</summary>
    public static VolumeInfo? Read(Places places, string? folder = null)
    {
        // Die Demo hat ein kleines Laufwerk, damit die Verteilung sichtbar wird. „--frei 3“ füllt es bis auf 3 %.
        if (places.IsDemo) return Demo(double.TryParse(Places.Argument(Environment.GetCommandLineArgs(), "--frei"), CultureInfo.InvariantCulture, out var free) ? free : 34);
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(folder ?? places.Home)!);
            return drive.IsReady && drive.TotalSize > 0 ? new(drive.TotalSize, drive.AvailableFreeSpace) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>Belegt sind immer 660 MB, nur die Größe des Laufwerks ändert sich.</summary>
    public static VolumeInfo Demo(double free)
    {
        const double used = 660e6;
        var total = Math.Round(used / (1 - Math.Clamp(free, 0, 99.9) / 100));
        return new((long)total, (long)(total - used));
    }
}
