using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace AbuCleaner.Core;

/// <summary>Sprache der App. Englisch ist der Standard, umgeschaltet wird in den Einstellungen.</summary>
public enum Language { English, German }

/// <summary>
/// Jeder sichtbare Text steht in beiden Sprachen an seiner Stelle: <c>L("English", "Deutsch")</c>. So kann keine Übersetzung fehlen.
/// Die Namen hier gelten im ganzen Projekt ohne Vorsatz (siehe Directory.Build.props).
/// </summary>
public static class Texts
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US"), De = CultureInfo.GetCultureInfo("de-DE");
    private static volatile Language current = Language.English;
    [ThreadStatic] private static Language? forced;

    /// <summary>Die Oberfläche hängt sich hier ein und baut alles neu, was einen Text oder eine Zahl gelesen hat.</summary>
    public static event Action? Reading;

    public static Language Current
    {
        get { if (forced is { } only) return only; Reading?.Invoke(); return current; }
        set => current = value;
    }
    public static string Code(this Language language) => language == Language.English ? "en" : "de";
    /// <summary>Unbekanntes und Fehlendes gilt als Englisch.</summary>
    public static Language Parse(string? code) => code == "de" ? Language.German : Language.English;

    /// <summary>Für Zahlen, Größen und Datum.</summary>
    public static CultureInfo Culture => Current == Language.English ? Us : De;

    public static string L(string english, string german) => Current == Language.English ? english : german;
    public static Phrase P(string english, string german) => new(english, german);
    /// <summary>Für Texte, in denen Zahlen, Größen oder andere Texte stecken: bildet jede Fassung ganz in ihrer Sprache.</summary>
    public static Phrase Both(Func<string> make) => new(In(Language.English, make), In(Language.German, make));

    public static T In<T>(Language language, Func<T> make)
    {
        var before = forced; forced = language;
        try { return make(); } finally { forced = before; }
    }
}

/// <summary>Ein Text, der länger lebt als ein Bild auf dem Schirm, etwa in Suchergebnissen. Er kennt beide Sprachen und wechselt deshalb mit.</summary>
public sealed record Phrase(string English, string German)
{
    public string Text => L(English, German);
    public override string ToString() => Text;
    [return: NotNullIfNotNull(nameof(phrase))] public static implicit operator string?(Phrase? phrase) => phrase?.Text;
    /// <summary>Namen und Meldungen des Systems, in beiden Sprachen gleich.</summary>
    [return: NotNullIfNotNull(nameof(same))] public static implicit operator Phrase?(string? same) => same is null ? null : new(same, same);
}

/// <summary>Ein Fehler, dessen Erklärung in beiden Sprachen vorliegt.</summary>
public interface IExplained { Phrase Reason { get; } }

public static class Explained
{
    public static Phrase Of(Exception error) => error is IExplained known ? known.Reason : new(error.Message, error.Message);
}

/// <summary>Etwas hat nicht geklappt, und der Grund gehört auf den Schirm.</summary>
public class ReportedException(Phrase reason) : IOException(reason.German), IExplained
{
    public Phrase Reason => reason;
    public override string Message => reason.Text;
}
