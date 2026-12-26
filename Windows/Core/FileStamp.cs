namespace AbuCleaner.Core;

/// <summary>
/// Fingerabdruck eines Objekts zum Zeitpunkt der Suche. Unmittelbar vor dem Entfernen wird er erneut geprüft:
/// Hat sich etwas geändert, bleibt es liegen. Größe und Datum zählen nur bei Dateien, Ordner ändern sich ständig.
/// </summary>
public sealed record FileStamp(ulong Volume, ulong Index, bool IsDirectory, long Size, long Modified)
{
    public static FileStamp Of(FileFacts facts) => new(facts.Volume, facts.Index, facts.IsDirectory, facts.IsDirectory ? 0 : facts.Size, facts.IsDirectory ? 0 : facts.Modified);
    public static FileStamp? Of(string path) => Fs.Stat(path) is { } facts ? Of(facts) : null;

    /// <summary>Nach dem Verschieben zwischen Ordnern bleibt die Identität gleich.</summary>
    public bool IsSameObject(FileStamp other) => Volume == other.Volume && Index == other.Index && IsDirectory == other.IsDirectory;
}
