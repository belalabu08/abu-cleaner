using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace AbuCleaner.App;

/// <summary>Farben von Abu Cleaner: Nachtblau, ein Verlauf von Indigo zu Türkis und warmes Licht für das, was gerade zählt. Dieselben Werte wie in der Mac-Fassung.</summary>
public static class Tone
{
    public const string Canvas = "canvas", Card = "card", Raised = "raised", Glass = "glass", Rim = "rim", Line = "line", Ink = "ink", InkSoft = "inkSoft", Accent = "accent", Glow = "glow",
        Selection = "selection", Alert = "alert", OnAlert = "onAlert", Good = "good", Caution = "caution", Free = "free", System = "system", Bar = "bar", Rest = "rest", White = "white";

    private static readonly Dictionary<string, (Color Light, Color Dark)> colors = new()
    {
        [Canvas] = Pair(0xF3F4FB, 0x0B0C1D), [Card] = Pair(0xFFFFFF, 0x15172F), [Raised] = Pair(0xFFFFFF, 0x4F58AE),
        [Glass] = (Hex(0xFFFFFF, .66), Hex(0xA9B2FF, .17)), [Rim] = (Hex(0x6A72E0, .2), Hex(0xFFFFFF, .16)), [Line] = Pair(0xD5D9EE, 0x2F3359),
        [Ink] = Pair(0x14162D, 0xECEEFC), [InkSoft] = Pair(0x4B5072, 0xB2B7D8), [Accent] = Pair(0x4A50DC, 0x95A1FF), [Glow] = Pair(0xFFC98A, 0xFFC98A),
        [Selection] = (Hex(0x6F7BFF, .42), Hex(0x6F7BFF, .42)), [Alert] = Pair(0xB3382F, 0xFF9484), [OnAlert] = Pair(0xFFFFFF, 0x240A08), [Good] = Pair(0x0F7F73, 0x5FE3D4),
        [Caution] = Pair(0x8A5A00, 0xFFC46E), [Free] = Pair(0x14173F, 0x14173F), [System] = Pair(0x636A99, 0x636A99), [Bar] = Pair(0x6B78EE, 0x6573E6), [Rest] = Pair(0x474D80, 0x474D80),
        [White] = Pair(0xFFFFFF, 0xFFFFFF),
    };
    private static (Color, Color) Pair(uint light, uint dark) => (Hex(light), Hex(dark));
    public static Color Hex(uint value, double alpha = 1) => Color.FromArgb((byte)Math.Round(alpha * 255), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
    public static Color Of(string tone, bool isDark) => isDark ? colors[tone].Dark : colors[tone].Light;

    private static ResourceDictionary light = [], dark = [];

    /// <summary>Schlüssel für eine Farbe mit eigener Deckkraft. Wird beim ersten Gebrauch angelegt.</summary>
    public static string At(string tone, double alpha)
    {
        var key = $"{tone}@{alpha:0.###}";
        if (!light.ContainsKey(key))
        {
            var (day, night) = colors[tone];
            light[key] = new SolidColorBrush(Color.FromArgb((byte)(day.A * alpha), day.R, day.G, day.B));
            dark[key] = new SolidColorBrush(Color.FromArgb((byte)(night.A * alpha), night.R, night.G, night.B));
        }
        return key;
    }

    public static void Install(Application app)
    {
        light = []; dark = [];
        foreach (var (key, (day, night)) in colors) { light[key] = new SolidColorBrush(day); dark[key] = new SolidColorBrush(night); }
        light["glassFill"] = Blend(true, (Hex(0xFFFFFF, .94), 0), (Hex(0xFFFFFF, .84), 1));
        dark["glassFill"] = Blend(true, (Over(.105), 0), (Over(.045), 1));
        light["glassEdge"] = Blend(false, (Hex(0xFFFFFF), 0), (Hex(0xFFFFFF, .45), .5), (Hex(0xFFFFFF, .8), 1));
        dark["glassEdge"] = Blend(false, (Hex(0xFFFFFF, .3), 0), (Hex(0xFFFFFF, .05), .5), (Hex(0xFFFFFF, .12), 1));
        light["glassShadow"] = new BoxShadows(new BoxShadow { OffsetY = 8, Blur = 30, Color = Hex(0x3A3FA8, .16) });
        dark["glassShadow"] = new BoxShadows(new BoxShadow { OffsetY = 8, Blur = 30, Color = Hex(0x000000, .34) });
        // Bedienelemente des Grundstils in den eigenen Farben
        foreach (var (dictionary, isDark) in new[] { (light, false), (dark, true) })
        {
            var accent = Of(Accent, isDark);
            foreach (var key in new[] { "SystemAccentColor", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3" }) dictionary[key] = accent;
            dictionary["ToolTipBackground"] = new SolidColorBrush(Of(Card, isDark)); dictionary["ToolTipForeground"] = new SolidColorBrush(Of(Ink, isDark)); dictionary["ToolTipBorderBrush"] = new SolidColorBrush(Of(Line, isDark));
            dictionary["FlyoutPresenterBackground"] = new SolidColorBrush(Of(Card, isDark)); dictionary["FlyoutBorderThemeBrush"] = new SolidColorBrush(Of(Line, isDark));
            dictionary["MenuFlyoutPresenterBackground"] = new SolidColorBrush(Of(Card, isDark)); dictionary["MenuFlyoutPresenterBorderBrush"] = new SolidColorBrush(Of(Line, isDark));
        }
        var resources = new ResourceDictionary();
        resources.ThemeDictionaries[ThemeVariant.Light] = light; resources.ThemeDictionaries[ThemeVariant.Dark] = dark;
        app.Resources = resources;
    }

    /// <summary>Glas im Dunkeln: ein Hauch Weiß über Nachtblau.</summary>
    private static Color Over(double white)
    {
        double alpha = 1 - (1 - white) * .4;
        byte Mix(double under) => (byte)((white * 255 + (1 - white) * .6 * under) / alpha);
        return Color.FromArgb((byte)(alpha * 255), Mix(0x0B), Mix(0x0D), Mix(0x26));
    }
    public static LinearGradientBrush Blend(bool isVertical, params (Color Color, double At)[] stops) => Slope(new(0, 0), isVertical ? new(0, 1) : new(1, 1), stops);
    public static LinearGradientBrush Slope(Point from, Point to, params (Color Color, double At)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new RelativePoint(from, RelativeUnit.Relative), EndPoint = new RelativePoint(to, RelativeUnit.Relative) };
        foreach (var (color, at) in stops) brush.GradientStops.Add(new GradientStop(color, at));
        return brush;
    }

    /// <summary>Verlauf der Hauptaktion. Weiße Schrift bleibt auf beiden Enden gut lesbar.</summary>
    public static readonly LinearGradientBrush Action = Slope(new(0, 0), new(1, 0), (Hex(0x6A48F2), 0), (Hex(0x3D5BE8), .5), (Hex(0x0E7CBF), 1));
    public static readonly LinearGradientBrush Orbit = Slope(new(0, 0), new(1, 1), (Hex(0x7F8CFF), 0), (Hex(0x36D6CC), 1));

    /// <summary>Benachbarte Farben sind auch bei Farbfehlsichtigkeit unterscheidbar, geprüft auf hellem und dunklem Grund.</summary>
    public static Color Category(StorageCategory category) => Hex(category switch
    {
        StorageCategory.Documents => 0xC98500, StorageCategory.Downloads => 0x8A5CC2, StorageCategory.Pictures => 0xD9628C, StorageCategory.Media => 0x2F7FD0, _ => 0x1C9C8E,
    });
    public static Color Kind(FileKind kind) => kind switch
    {
        FileKind.Video => Hex(0x5B6BE8), FileKind.Photo => Hex(0xC98500), FileKind.Music => Hex(0x8A5CC2), FileKind.Document => Hex(0xD9628C), FileKind.Archive => Hex(0x2F7FD0), _ => Hex(0x636A99),
    };
    /// <summary>Farbe eines Ordners: die seines Bereichs, eigene Ordner in warmem Rot, versteckte in Indigo. Gibt es denselben Bereich mehrfach, wechselt die Helligkeit.</summary>
    public static Color Folder(StorageCategory? category, bool isHidden, int step)
    {
        var color = category is { } known ? Category(known) : Hex(isHidden ? 0x7178C8u : 0xC4604Au);
        double lift = new[] { 0, .5, .06, .58 }[step % 4];
        byte Up(byte value) => (byte)(value + (255 - value) * lift);
        return Color.FromRgb(Up(color.R), Up(color.G), Up(color.B));
    }
    public static string RiskTone(Risk risk) => risk switch { Core.Risk.Low => Accent, Core.Risk.Medium => Caution, _ => Alert };
}
