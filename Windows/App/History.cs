using System.Globalization;
using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AbuCleaner.App;

public static class HistoryScreen
{
    private static AppModel Model => AppModel.Shared;

    public static Control Make() => Ui.V(0,
        new Live(() => Parts.Header(L("History", "Verlauf"), Model.HistoryTab.Value == HistoryTab.Cleaned ? L("What you’ve removed", "Was du entfernt hast") : L("How your free space changes", "Wie sich dein Platz verändert"))),
        Parts.SubBar(new TabPicker<HistoryTab>(Model.HistoryTab, (HistoryTab.Cleaned, L("Cleaned up", "Aufgeräumt")), (HistoryTab.Space, L("Free space", "Freier Platz")))),
        new Live(() => Model.HistoryTab.Value == HistoryTab.Cleaned ? Sessions() : Space(Model.SpaceSamples.Value), () => Model.HistoryTab.Value, new(0, 14)).Fill());

    private static Control Sessions()
    {
        var entries = Model.Entries.Value;
        if (entries.Count == 0) return Parts.Message(L("Nothing removed yet", "Noch nichts entfernt"));
        return Ui.Scroll(Ui.Rows(SessionReport.Group(entries), report =>
        {
            var open = report.Entries.Where(entry => entry.CanRestore).ToList();
            return Ui.V(10, Ui.H(12, Ui.V(3, Ui.Bold(report.Date.Day(), 15), Ui.Soft(OverviewScreen.Summary(report))).Fill(), open.Count > 1 ? Buttons.Side(L("Restore all", "Alle zurückholen"), () => Model.Restore(open)) : null), Ui.Card(Ui.Rows(report.Entries, Row)));
        }, false, 20).Pad(32, 0, 32, 32));
    }

    private static Control Row(HistoryEntry entry) => Ui.H(12,
        Ui.V(2, Ui.Medium(entry.Name), Ui.Soft((entry.Kind == HistoryKind.File ? Model.Places.Short(entry.OriginalPath) + ", " : "") + entry.Date.Moment(), 11).Tip(entry.OriginalPath)).Fill(), Ui.Text(entry.Bytes.Size()),
        entry.RestoredAt is not null ? Ui.Tag(L("Restored", "Zurückgeholt"), Tone.Accent) : entry.Kind == HistoryKind.Program ? Ui.Tag(L("Uninstalled", "Deinstalliert")) : entry.EmptiedAt is not null ? Ui.Tag(L("Deleted", "Gelöscht")) : Buttons.Side(L("Restore", "Zurückholen"), () => Model.Restore([entry])).Says(L($"Restore {entry.Name}", $"{entry.Name} zurückholen"))).Pad(16, 9);

    private static Control Space(IReadOnlyList<SpaceSample> samples)
    {
        if (samples.Count < 2) return Parts.Message(L("Your chart starts on day two", "Ab dem zweiten Tag gibt es eine Kurve"));
        var picked = new State<int?>(null); var recent = Enumerable.Range(0, samples.Count).Reverse().Take(10).ToList();
        return Ui.Scroll(Ui.V(20,
            Ui.Card(Ui.V(12, new Live(() => { var sample = samples[picked.Value ?? samples.Count - 1]; return Ui.V(4, Ui.Display(sample.Available.Size(), 23), Ui.Soft(L($"free, {sample.Date.Day()}", $"frei, {sample.Date.Day()}"))); }), new SpaceCurve(samples, picked).Size(height: 240).Says(L("Free space over time", "Freier Speicher im Zeitverlauf")), Ui.Soft(L("Axis doesn’t start at zero", "Achse beginnt nicht bei null"), 11)).Pad(20)),
            Ui.Card(Ui.Rows(recent, index =>
            {
                var change = index > 0 ? samples[index].Available - samples[index - 1].Available : 0;
                return Ui.H(16, Ui.Text(samples[index].Date.Day()).Fill(), index > 0 ? Ui.Soft(change == 0 ? L("no change", "unverändert") : (change > 0 ? "+" : "−") + Math.Abs(change).Size(), 13) : null, Ui.Text(samples[index].Available.Size()).Size(90).AlignEnd()).Pad(16, 8);
            }))).Pad(32, 0, 32, 32));
    }
}

/// <summary>Freier Platz über die Tage. Der Zeiger wählt einen Tag, die Zahl darüber nennt ihn.</summary>
public sealed class SpaceCurve : Control
{
    private const double Right = 74, Foot = 24;
    private readonly IReadOnlyList<SpaceSample> samples; private readonly State<int?> picked; private readonly double low, high, step;

    public SpaceCurve(IReadOnlyList<SpaceSample> samples, State<int?> picked)
    {
        this.samples = samples; this.picked = picked;
        double least = samples.Min(sample => sample.Available), most = samples.Max(sample => sample.Available), span = Math.Max(most - least, most * .02);
        // Runde Schritte in der Einheit, die auch danebensteht.
        var unit = Math.Pow(1024, Math.Floor(Math.Log(Math.Max(1024, span / 3), 1024))); var rough = span / 3 / unit; var scale = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        step = unit * scale * new[] { 1.0, 2, 5, 10 }.First(factor => factor * scale >= rough);
        low = Math.Floor(least / step) * step; high = Math.Ceiling(most / step) * step; if (high <= low) high = low + step;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual(); picked.Changed += InvalidateVisual;
        PointerMoved += (_, e) => picked.Value = Nearest(e.GetPosition(this).X); PointerExited += (_, _) => picked.Value = null;
    }
    private double X(int index)
    {
        double from = samples[0].Date.Ticks, to = samples[^1].Date.Ticks;
        return 5 + (Bounds.Width - Right - 10) * (to > from ? (samples[index].Date.Ticks - from) / (to - from) : 0);
    }
    private double Y(double bytes) => 8 + (Bounds.Height - Foot - 16) * (1 - (bytes - low) / (high - low));
    private int Nearest(double x) => Enumerable.Range(0, samples.Count).MinBy(index => Math.Abs(X(index) - x));

    public override void Render(DrawingContext context)
    {
        var isDark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        IBrush Ink(string tone) => new SolidColorBrush(Tone.Of(tone, isDark));
        void Write(string text, Func<FormattedText, Point> at) { var shaped = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.Face), 11, Ink(Tone.InkSoft)); context.DrawText(shaped, at(shaped)); }
        context.FillRectangle(Brushes.Transparent, new(Bounds.Size));
        for (var bytes = low; bytes <= high + step / 2; bytes += step)
        {
            var y = Math.Round(Y(bytes)) + .5; context.DrawLine(new Pen(Ink(Tone.Line)), new(0, y), new(Bounds.Width - Right, y));
            Write(((long)bytes).Size(), text => new(Bounds.Width - Right + 8, y - text.Height / 2));
        }
        var last = double.NegativeInfinity;
        for (var mark = 0; mark <= 4; mark++)
        {
            var index = Nearest(5 + (Bounds.Width - Right - 10) * mark / 4); var x = X(index);
            if (x - last < 60) continue;
            last = x; Write(samples[index].Date.ToString(L("MMM d", "d. MMM"), Culture), text => new(Math.Clamp(x - text.Width / 2, 0, Bounds.Width - Right - text.Width), Bounds.Height - text.Height));
        }
        var line = new StreamGeometry();
        using (var draw = line.Open()) { draw.BeginFigure(new(X(0), Y(samples[0].Available)), false); for (var index = 1; index < samples.Count; index++) draw.LineTo(new(X(index), Y(samples[index].Available))); draw.EndFigure(false); }
        context.DrawGeometry(null, new Pen(Ink(Tone.Accent), 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), line);
        var shown = picked.Peek ?? samples.Count - 1;
        if (picked.Peek is not null) context.DrawLine(new Pen(Ink(Tone.InkSoft), 1) { }, new(X(shown), 0), new(X(shown), Bounds.Height - Foot));
        context.DrawEllipse(Ink(Tone.Accent), new Pen(Ink(Tone.Card), 2), new(X(shown), Y(samples[shown].Available)), 5.5, 5.5);
    }
}
