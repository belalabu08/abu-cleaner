using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;

namespace AbuCleaner.App;

public static class OverviewScreen
{
    private static AppModel Model => AppModel.Shared;
    private static bool IsMeasured => Model.LastAnalysis.Value is not null && Model.HomeMap.Value is not null && !Model.IsAnalyzing.Value;

    /// <summary>Von oben nach unten, wie sie im Lichtspeicher liegen. Windows ist der Grund.</summary>
    private static List<Stratum> Strata(VolumeInfo volume)
    {
        var parts = !IsMeasured ? [] : Enum.GetValues<StorageCategory>().Select(category => new Stratum(category.ToString(), category.Title(), Model.Usage(category), Tone.Category(category))).Where(stratum => stratum.Bytes > 0).ToList();
        // Feste Verknüpfungen zählen beim Messen mehrfach; der Rest darf deshalb nicht negativ werden.
        var rest = Math.Max(0, volume.Used - parts.Sum(part => part.Bytes));
        return [.. parts, new Stratum("system", IsMeasured ? "Windows, Übriges" : "Belegt", rest, Tone.Hex(0x636A99), IsMeasured ? LayerStyle.Plain : LayerStyle.Sea)];
    }

    public static Control Make()
    {
        var highlighted = new State<string?>(null); var isNarrow = new State<bool>(false);
        var page = Ui.V(0,
            new Live(() => Parts.Header("Übersicht", "Dein PC auf einen Blick",
                Model.IsAnalyzing.Value ? Buttons.Side("Abbrechen", Model.CancelAnalysis).Escape() : IsMeasured ? Buttons.Side("Neu untersuchen", Model.Analyze) : null)),
            new Live(() => Model.Volume.Value is { } volume ? Storage(volume, highlighted, isNarrow) : null).Pad(32, 0),
            Ui.Scroll(new Live(Below, () => IsMeasured, new(0, 14)).Pad(32, 18, 32, 28)).Fill());
        page.SizeChanged += (_, e) => isNarrow.Value = e.NewSize.Width < 830;
        return page;
    }

    private static Control Below()
    {
        var list = new StackPanel { Spacing = 18 };
        if (Model.Volume.Value is null) list.Children.Add(Ui.Card(Parts.Message("Speicher nicht lesbar", symbol: "drive", actions: Buttons.Side("Erneut versuchen", Model.RefreshVolume))));
        if (Model.CurrentReport is { } report)
            list.Children.Add(Ui.Card(Ui.H(14, new CoreMark(Mood.Content, 44), Ui.V(3, Ui.Bold("Gerade aufgeräumt"), Ui.Soft(Summary(report), wraps: true)).Fill(),
                Buttons.Side("Ansehen", () => { Model.HistoryTab.Value = HistoryTab.Cleaned; Model.Open(Page.History); })).Pad(16)));
        list.Children.Add(IsMeasured ? Suggestions() : Shortcuts().Arrives(1));
        return list;
    }

    /// <summary>Links wie voll, in der Mitte der nächste Schritt, rechts wofür der Platz draufgeht. Vor und nach der Untersuchung gleich aufgeteilt.</summary>
    private static Control Storage(VolumeInfo volume, State<string?> highlighted, State<bool> isNarrow)
    {
        var narrow = isNarrow.Value; var strata = Strata(volume); List<Stratum> legend = [new(VesselView.Free, "Frei", volume.Available, Tone.Hex(0x14173F)), .. strata];
        Control Reading()
        {
            var shown = highlighted.Value == VesselView.Free ? null : legend.FirstOrDefault(stratum => stratum.Id == highlighted.Value);
            return Ui.V(3, Ui.Display((shown?.Bytes ?? volume.Available).Size(), narrow ? 30 : 38),
                Ui.Soft(shown is null ? $"frei von {volume.Total.Size()}" : $"{shown.Title} · {(shown.Bytes / (double)Math.Max(1, volume.Total)).Share()}", 13), Trend() is { } trend ? Ui.Soft(trend) : null);
        }
        var busy = Model.Guide.IsBusy;
        Control right = IsMeasured ? Legend(legend, highlighted, narrow) : Model.IsAnalyzing.Value ? Progress() : Ui.V(14, Ui.Display("Wohin geht\nder Platz?", 17), Buttons.Side("PC untersuchen", Model.Analyze));
        return new NightStage(Ui.H(narrow ? 18 : 26,
            Ui.H(12, new VesselView("übersicht", strata, highlighted, volume.Total, Model.IsAnalyzing.Value, select: _ => OpenFolders()).Size(narrow ? 104 : 140, 206), new TideMarks(volume).Size(narrow ? 52 : 58, 206)),
            Ui.V(18, new Live(Reading), Ui.V(8, Buttons.Main("Schnell bereinigen", () => Clean(CleanMode.Quick), !busy).Tip(CleanMode.Quick.Summary()), Buttons.Side("Gründlich bereinigen", () => Clean(CleanMode.Thorough), !busy).Tip(CleanMode.Thorough.Summary()))).Middle().Fill(),
            new Border { Width = 1, Height = 230 }.Tint(Border.BackgroundProperty, Tone.At(Tone.White, .14)), right.Size(narrow ? 236 : 276)).Size(height: 250).Pad(narrow ? 18 : 26, 0, narrow ? 16 : 22, 0));
    }

    private static void Clean(CleanMode mode) { Model.Guide.Start(mode); Model.Open(Page.Guide); }
    private static void OpenFolders() { Model.StorageTab.Value = StorageTab.Folders; Model.Open(Page.Storage); }

    private static string? Trend() => SpaceHistory.Change(Model.SpaceSamples.Value, 30) is { } change && Math.Abs(change.Bytes) >= 100_000_000 ? $"{(change.Bytes > 0 ? "+" : "−")}{Math.Abs(change.Bytes).Size()} seit {change.Since.Day()}" : null;

    private static Control Progress()
    {
        var files = Ui.Soft("", 13);
        return Ui.Z(new Ticker(.2, () => files.Text = Model.Storage.State.Peek == ScanState.Running ? Model.Storage.Meter.Now.Files.Counted("Datei", "Dateien") : "Gleich fertig"), Ui.V(4, Ui.Display("Suche läuft", 16), files));
    }

    private static Control Legend(IReadOnlyList<Stratum> strata, State<string?> highlighted, bool isNarrow)
    {
        var size = isNarrow ? 12 : 13; var list = new StackPanel { Spacing = 1 };
        foreach (var stratum in strata)
            list.Children.Add(new LegendRow(highlighted, stratum.Id, Ui.H(10, Ui.Swatch(stratum.Color, stratum.Id == VesselView.Free), Ui.Text(stratum.Title, size).Fill(), Ui.Text(stratum.Bytes.Size(), size)), OpenFolders).Tip("Im Speicher ansehen"));
        return list;
    }

    /// <summary>Einstieg für alle, die schon wissen, was sie suchen.</summary>
    private static Control Shortcuts()
    {
        static Control Card(string symbol, string title, string text, Action action) => Parts.CardButton(Ui.Card(Ui.V(14, new Icon(symbol, 25, Tone.Accent, 1.5).Left(), Ui.V(3, Ui.Bold(title, 14), Ui.Soft(text))).Pad(18)), action).Says($"{title}: {text}");
        return Ui.V(10, Parts.SectionTitle("Selbst nachsehen"), Ui.Even(14,
            Card("pageclock", "Große Dateien", "Was viel Platz braucht", () => { Model.StorageTab.Value = StorageTab.Large; Model.Open(Page.Storage); }),
            Card("copies", "Doppeltes", "Gleiche Dateien und Fotos", () => Model.Open(Page.Duplicates)),
            Card("grid", "Programme", "Samt Resten entfernen", () => { Model.AppsTab.Value = AppsTab.Installed; Model.Open(Page.Apps); })));
    }

    private static Control Suggestions()
    {
        var list = new StackPanel(); var found = Model.Suggestions;
        if (found.Count == 0) list.Children.Add(Ui.H(14, new CoreMark(Mood.Content, 44), Ui.Text("Alles sauber")).Left().Pad(16));
        foreach (var suggestion in found) { list.Children.Add(new SuggestionRow(suggestion.Title, suggestion.Reason, () => Model.Follow(suggestion), suggestion.Risk, suggestion.Bytes)); list.Children.Add(Ui.Divider()); }
        list.Children.Add(new SuggestionRow("Doppeltes", "Gleiche Dateien und Fotos suchen", () => Model.Open(Page.Duplicates)));
        return Ui.V(10, Parts.SectionTitle("Vorschläge"), Ui.Card(list));
    }

    /// <summary>Kurzer Satz zum Ergebnis einer Sitzung.</summary>
    public static string Summary(SessionReport report)
    {
        var parts = new List<string> { $"{report.Entries.Count(entry => entry.RestoredAt is null).Counted("Objekt", "Objekte")} · {report.Moved.Size()}" };
        if (report.Freed > 0) parts.Add($"{report.Freed.Size()} frei");
        if (report.Moved - report.Freed > 0) parts.Add($"{(report.Moved - report.Freed).Size()} im Papierkorb");
        if (report.Restored > 0) parts.Add($"{report.Restored} zurückgeholt");
        return string.Join(" · ", parts);
    }
}

/// <summary>Die ganze Zeile führt zum Vorschlag. Hinweis und Größe stehen in jeder Zeile an derselben Stelle.</summary>
public sealed class SuggestionRow : Tap
{
    private readonly Icon arrow;
    public SuggestionRow(string title, string text, Action action, Risk? risk = null, long? bytes = null) : base(new Panel(), action, false)
    {
        arrow = new Icon("right", 12, Tone.InkSoft, 2.4).Soft(RenderTransformProperty);
        Content = new HoverRow(Ui.H(16, Ui.V(2, Ui.Bold(title), Ui.Soft(text)).Fill(), risk is { } known ? Parts.RiskBadge(known).Size(104) : null, bytes is { } size ? Ui.Bold(size.Size()).Size(84).AlignEnd() : null, arrow)) { Padding = new(18, 9, 18, 11) };
        this.Says(string.Join(", ", new[] { title, risk?.Title(), bytes?.Size() }.OfType<string>()));
    }
    protected override void Update()
    {
        if (arrow is null) return;
        arrow.Tint(Icon.BrushProperty, IsPointerOver ? Tone.Accent : Tone.InkSoft);
        arrow.RenderTransform = TransformOperations.Parse(IsPointerOver && !Motion.IsReduced ? "translate(3px,0px)" : "translate(0px,0px)");
    }
}
