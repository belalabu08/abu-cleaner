namespace AbuCleaner.Core;

/// <summary>Zahlen und Daten, wie sie in der gewählten Sprache üblich sind. Größen zählen wie im Explorer in 1024er-Schritten.</summary>
public static class Format
{
    private const double Step = 1024;

    public static string Size(this long bytes)
    {
        if (bytes < 1024) return bytes == 1 ? "1 Byte" : L($"{bytes} bytes", $"{bytes} Bytes");
        double value = bytes;
        string[] units = ["KB", "MB", "GB", "TB"];
        var unit = -1;
        do { value /= Step; unit++; } while (value >= 999.5 && unit < units.Length - 1);
        var digits = unit == 0 || value >= 99.95 ? 0 : value >= 9.995 || unit == 1 ? 1 : 2;
        return $"{Math.Round(value, digits, MidpointRounding.AwayFromZero).ToString("0." + new string('#', digits), Culture)} {units[unit]}";
    }
    public static string ShortSize(this long bytes) => bytes >= Step * Step * Step * Step ? $"{(bytes / Math.Pow(Step, 4)).ToString("0.0", Culture)} TB"
        : bytes >= Step * Step * Step ? $"{(bytes / Math.Pow(Step, 3)).ToString(bytes < 10 * Math.Pow(Step, 3) ? "0.#" : "0", Culture)} GB" : $"{bytes / (1 << 20)} MB";
    public static string Memory(this long bytes) { var value = bytes / Math.Pow(Step, 3); return value < 1 ? $"{Math.Round(value * 1024)} MB" : $"{value.ToString("0.#", Culture)} GB"; }
    public static string Counted(this int count, string one, string many) => $"{count.ToString("N0", Culture)} {(count == 1 ? one : many)}";
    public static string Day(this DateTime date) => date.ToString(L("MMMM d, yyyy", "d. MMMM yyyy"), Culture);
    public static string Moment(this DateTime date) => date.ToString(L("MMMM d, yyyy 'at' h:mm tt", "d. MMMM yyyy 'um' HH:mm"), Culture);
    /// <summary>Im Englischen steht das Prozentzeichen direkt an der Zahl.</summary>
    private static string Mark(string number) => L($"{number}%", $"{number} %");
    public static string Percent(this double share) => Mark($"{Math.Round(share * 100)}");
    /// <summary>Anteil, der nie fälschlich 0 oder 100 zeigt.</summary>
    public static string Share(this double share) => share <= 0 ? Mark("0") : share < 0.01 ? Mark("< 1") : share is > 0.99 and < 1 ? Mark("> 99") : share.Percent();
    /// <summary>Übertragungsrate, unter 1 KB/s als Ruhe.</summary>
    public static string Rate(this double bytes) => bytes < 1024 ? "0 KB/s" : bytes < 1023.5 * 1024 ? $"{Math.Round(bytes / 1024)} KB/s" : $"{(bytes / 1048576).ToString(bytes < 99.5 * 1048576 ? "0.0" : "0", Culture)} MB/s";
}
