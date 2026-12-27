using System.Text.Json;
using AbuCleaner.Core;
using Avalonia;
using Avalonia.Styling;

namespace AbuCleaner.App;

public enum Look { System, Light, Dark }

/// <summary>Bewusst wenige Schalter. Im Demo-Modus gelten sie nur bis zum Beenden.</summary>
public sealed class AppSettings
{
    public readonly State<bool> ShowsTray = new(true), Notifies = new(false), SimpleMode = new(false), IntroDone = new(false);
    public readonly State<Look> Look = new(App.Look.System);
    public readonly State<Language> Language = new(Core.Language.English);
    public readonly State<int> IntroStep = new(0);
    private readonly string? file;

    public AppSettings(Places places, string[] arguments)
    {
        // „--einstellungen Name“ behält die Demo-Einstellungen über einen Neustart, um den ersten und zweiten Start zu prüfen.
        var kept = Places.Argument(arguments, "--einstellungen");
        // Umschalten baut alles neu auf, was einen Text oder eine Zahl zeigt. Gelesen wird manchmal auch im Hintergrund, dort gibt es nichts aufzubauen.
        Reading += () => { if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) _ = Language.Value; };
        Language.Changed += Speak;
        file = !places.IsDemo ? Path.Combine(places.Support, "einstellungen.json") : kept is not null ? Path.Combine(places.Support, $"einstellungen-{kept}.json") : null;
        if (file is null) IntroDone.Value = !arguments.Contains("--einfuehrung"); else Load();
        if (places.IsDemo && Places.Argument(arguments, "--sprache") is { } wanted) Language.Value = Parse(wanted);
        Speak();
        foreach (var signal in new Signal[] { ShowsTray, Notifies, SimpleMode, IntroDone, Look, IntroStep, Language }) signal.Changed += Save;
        Look.Changed += Apply;
    }

    private void Load()
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file!));
            var root = document.RootElement;
            bool Flag(string name, bool otherwise) => root.TryGetProperty(name, out var value) ? value.ValueKind == JsonValueKind.True : otherwise;
            int Number(string name) => root.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;
            ShowsTray.Value = Flag("infobereich", true); Notifies.Value = Flag("mitteilungen", false); SimpleMode.Value = Flag("einfach", false); IntroDone.Value = Flag("einfuehrungFertig", false);
            IntroStep.Value = Math.Clamp(Number("einfuehrungSchritt"), 0, 20); Look.Value = (Look)Math.Clamp(Number("erscheinungsbild"), 0, 2);
            Language.Value = Parse(root.TryGetProperty("sprache", out var code) && code.ValueKind == JsonValueKind.String ? code.GetString() : null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
    }

    private void Save()
    {
        if (file is null) return;
        try
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteBoolean("infobereich", ShowsTray.Peek); writer.WriteBoolean("mitteilungen", Notifies.Peek); writer.WriteBoolean("einfach", SimpleMode.Peek); writer.WriteBoolean("einfuehrungFertig", IntroDone.Peek);
                writer.WriteNumber("einfuehrungSchritt", IntroStep.Peek); writer.WriteNumber("erscheinungsbild", (int)Look.Peek); writer.WriteString("sprache", Language.Peek.Code());
                writer.WriteEndObject();
            }
            SafeFile.Write(file, stream.ToArray());
        }
        // Ohne Schreibrecht gelten die Schalter bis zum Beenden.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private void Speak()
    {
        Current = Language.Peek;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.CurrentUICulture = Culture;
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = Culture;
    }

    /// <summary>Gilt nur für Abu Cleaner. Ohne eigene Vorgabe folgt die App Windows.</summary>
    public void Apply()
    {
        if (Application.Current is { } app) app.RequestedThemeVariant = Look.Peek switch { App.Look.Light => ThemeVariant.Light, App.Look.Dark => ThemeVariant.Dark, _ => ThemeVariant.Default };
    }
}
