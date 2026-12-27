namespace AbuCleaner.Core;

/// <summary>Verständliche Einschätzung, was beim Entfernen schiefgehen kann.</summary>
public enum Risk { Low, Medium, High }

public static class RiskText
{
    public static string Title(this Risk risk) => risk switch { Risk.Low => L("Safe", "Unbedenklich"), Risk.Medium => L("Quick check", "Kurz prüfen"), _ => L("Check carefully", "Genau prüfen") };
    public static string Text(this Risk risk) => risk switch
    {
        Risk.Low => L("Gets recreated, or is a duplicate.", "Entsteht neu oder ist doppelt."),
        Risk.Medium => L("Usually easy to download again. Still need it?", "Meist neu ladbar. Noch gebraucht?"),
        _ => L("May contain personal files.", "Kann Persönliches enthalten."),
    };
    /// <summary>Installationsdateien lassen sich erneut laden, alles andere kann einmalig sein.</summary>
    public static Risk OfFile(string path) => SafetyPolicy.InstallerExtensions.Contains(SafetyPolicy.Extension(path)) ? Risk.Medium : Risk.High;
}
