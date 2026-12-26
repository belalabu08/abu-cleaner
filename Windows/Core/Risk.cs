namespace AbuCleaner.Core;

/// <summary>Verständliche Einschätzung, was beim Entfernen schiefgehen kann.</summary>
public enum Risk { Low, Medium, High }

public static class RiskText
{
    public static string Title(this Risk risk) => risk switch { Risk.Low => "Unbedenklich", Risk.Medium => "Kurz prüfen", _ => "Genau prüfen" };
    public static string Text(this Risk risk) => risk switch
    {
        Risk.Low => "Entsteht neu oder ist doppelt.",
        Risk.Medium => "Meist neu ladbar. Noch gebraucht?",
        _ => "Kann Persönliches enthalten.",
    };
    /// <summary>Installationsdateien lassen sich erneut laden, alles andere kann einmalig sein.</summary>
    public static Risk OfFile(string path) => SafetyPolicy.InstallerExtensions.Contains(SafetyPolicy.Extension(path)) ? Risk.Medium : Risk.High;
}
