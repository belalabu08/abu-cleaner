using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AbuCleaner.App;

/// <summary>Eine Schicht im Lichtspeicher.</summary>
public sealed record Stratum(string Id, string Title, long Bytes, Color Color, LayerStyle Style = LayerStyle.Plain);

/// <summary>
/// Der Lichtspeicher: ein Glasgefäß, in dem Licht wie Wasser steht. Die Höhe jeder Schicht entspricht ihrem Anteil.
/// Mit <c>capacity</c> ist es oben offen und zeigt den freien Platz als Nachthimmel, ohne füllen die Schichten es ganz.
/// Gezeichnet wird es im Lichtraum, hier liegen Ort, Beschriftung und Bedienung.
/// </summary>
public sealed class VesselView : Beacon
{
    public const string Free = "free";
    /// <summary>Bleibt beim Neuaufbau gleich, damit der Pegel weiterläuft, statt neu zu füllen.</summary>
    private readonly string slot;
    private readonly IReadOnlyList<(Stratum Stratum, double From, double To)> spans; private readonly long? capacity;
    private readonly State<string?> highlighted; private readonly Action<string>? select;
    private readonly bool isSearching; private readonly string key; private readonly (double, double)? origin;
    private readonly Dictionary<string, Control> names = [];

    /// <summary>Anteile an der Höhe. Mehrfach Gezähltes kann die Summe übersteigen, deshalb gilt immer die Summe aus <see cref="VolumeInfo"/>.</summary>
    public static List<(Stratum Stratum, double From, double To)> Spans(IReadOnlyList<Stratum> strata, long? capacity)
    {
        var used = strata.Sum(stratum => stratum.Bytes); double whole = Math.Max(1, capacity ?? used), edge = capacity is null ? 0 : 1 - Math.Min(1, used / whole);
        return strata.Select(stratum => { var from = edge; edge = Math.Min(1, edge + stratum.Bytes / whole); return (stratum, from, edge); }).ToList();
    }

    /// <param name="strata">Von oben nach unten.</param>
    /// <param name="origin">Wechselt der Inhalt ganz, wachsen die neuen Schichten hier heraus.</param>
    public VesselView(string slot, IReadOnlyList<Stratum> strata, State<string?> highlighted, long? capacity = null, bool isSearching = false, bool showsNames = false, string key = "", (double, double)? origin = null, Action<string>? select = null)
    {
        this.slot = slot; this.capacity = capacity; this.highlighted = highlighted; this.select = select; this.isSearching = isSearching; this.key = key; this.origin = origin;
        spans = Spans(strata, capacity);
        var panel = new Canvas { Background = Brushes.Transparent, ClipToBounds = true };
        if (showsNames)
            foreach (var (stratum, from, to) in spans)
            {
                var ink = new SolidColorBrush(VesselColors.IsDeep(stratum.Color) ? Colors.White : Tone.Hex(0x07081C));
                TextBlock Say(string text) => new() { Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = ink, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                var name = Ui.H(8, Say(stratum.Title).Fill(), Say((to - from).Share())).Pad(18, 0, 14, 0); name.IsHitTestVisible = false; name.Soft(OpacityProperty);
                names[stratum.Id] = name; panel.Children.Add(name);
            }
        panel.SizeChanged += (_, e) =>
        {
            foreach (var (stratum, from, to) in spans)
            {
                if (!names.TryGetValue(stratum.Id, out var name)) continue;
                var height = (to - from) * e.NewSize.Height;
                name.IsVisible = height >= 22; name.Width = Math.Max(0, e.NewSize.Width - 32); name.Height = height; Canvas.SetTop(name, from * e.NewSize.Height);
            }
        };
        if (showsNames && Motion.Arriving && !Motion.IsStill) { panel.Opacity = 0; panel.AttachedToVisualTree += (_, _) => Motion.Run(panel, .25, x => panel.Opacity = x, delay: Motion.IsReduced ? 0 : .28); }
        Child = panel;
        if (select is not null) Cursor = new Cursor(StandardCursorType.Hand);
        this.Says(L("Storage breakdown: ", "Speicherverteilung: ") + string.Join(", ", (capacity is { } total ? [(L("Free", "Frei"), Math.Max(0, total - strata.Sum(stratum => stratum.Bytes)))] : Array.Empty<(string, long)>())
            .Concat(strata.Where(stratum => stratum.Title.Length > 0).Select(stratum => (stratum.Title, stratum.Bytes))).Select(part => $"{part.Item1} {part.Item2.Size()}")));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); highlighted.Changed += Shine; Fade(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); highlighted.Changed -= Shine; }
    private void Shine() { Fade(); Again(); }
    private bool IsLit(string id) => highlighted.Peek is null || highlighted.Peek == id;
    private void Fade() { foreach (var (id, name) in names) name.Opacity = IsLit(id) ? 1 : .55; }

    protected override void Moved(LightState light, Rect frame) => light.Put(slot, new Vessel(capacity is not null, frame,
        spans.Select(span => new Layer(span.Stratum.Id, span.To - span.From, span.Stratum.Color, span.Stratum.Style, IsLit(span.Stratum.Id))).ToList(), isSearching, key, origin));
    protected override void Gone(LightState light) => light.Put(slot, (Vessel?)null);

    private string? At(PointerEventArgs e)
    {
        var height = e.GetPosition(this).Y / Math.Max(1, Bounds.Height);
        if (capacity is not null && height < (spans.Count > 0 ? spans[0].From : 1)) return Free;
        return spans.FirstOrDefault(span => height >= span.From && height < span.To).Stratum?.Id;
    }
    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); highlighted.Value = At(e); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); highlighted.Value = null; }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); if (select is not null && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && At(e) is { } id) { e.Handled = true; select(id); } }
}

/// <summary>Zeile einer Legende. Leuchtet zusammen mit ihrer Schicht auf.</summary>
public sealed class LegendRow : Border
{
    private readonly State<string?> highlighted; private readonly string id;
    public LegendRow(State<string?> highlighted, string id, Control child, Action? action = null, double radius = 8)
    {
        this.highlighted = highlighted; this.id = id; CornerRadius = new(radius); Padding = new(8, 4);
        Child = child;
        if (action is not null) { Cursor = new Cursor(StandardCursorType.Hand); PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && !(e.Source as Visual).IsInside<Button>()) { e.Handled = true; action(); } }; }
        Shade();
    }
    private void Shade() => this.Tint(BackgroundProperty, highlighted.Peek == id ? Tone.Selection : Tone.At(Tone.Selection, 0));
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); highlighted.Changed += Shade; Shade(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); highlighted.Changed -= Shade; }
    protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); highlighted.Value = id; }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if (highlighted.Peek == id) highlighted.Value = null; }
}

/// <summary>Pegel neben dem Gefäß: wie viel frei und wie viel belegt ist, jeweils auf Höhe des eigenen Bereichs.
/// Die beiden Mitten liegen immer eine halbe Gefäßhöhe auseinander, die Angaben stoßen deshalb nie zusammen.</summary>
public sealed class TideMarks : Canvas
{
    /// <param name="isMirrored">Steht links vom Gefäß statt rechts.</param>
    public TideMarks(VolumeInfo volume, bool isMirrored = false)
    {
        var free = Math.Clamp(volume.Available / (double)Math.Max(1, volume.Total), 0, 1);
        (Border Line, Control Text, double From, double To) Mark(double share, string title, double from, double to)
        {
            var line = new Border { Width = 2, CornerRadius = new(1) }.Tint(Border.BackgroundProperty, Tone.At(Tone.Ink, .5)); var text = Ui.V(0, Ui.Bold(share.Share()), Ui.Soft(title, 11));
            Children.Add(line); Children.Add(text);
            return (line, text, from, to);
        }
        var marks = new[] { Mark(free, L("free", "frei"), 0, free), Mark(1 - free, L("used", "belegt"), free, 1) };
        SizeChanged += (_, e) =>
        {
            const double half = 17; var height = e.NewSize.Height;
            foreach (var (line, text, from, to) in marks)
            {
                var length = Math.Max(2, (to - from) * height - 6); var middle = (from + to) / 2 * height;
                line.Height = length; SetTop(line, middle - length / 2); SetTop(text, Math.Min(height - half, Math.Max(half, middle)) - half);
                if (isMirrored) { SetRight(line, 0); SetRight(text, 10); } else SetLeft(text, 10);
            }
        };
    }
}
