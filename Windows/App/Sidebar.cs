using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;

namespace AbuCleaner.App;

/// <summary>Die Bereiche nach Aufgabe geordnet, mit dem, was gerade läuft oder gefunden wurde, und dem freien Platz unten.</summary>
public sealed class Sidebar : Decorator
{
    public const double Wide = 276;
    /// <summary>Hier geht die Nacht in den Horizont über, deshalb steht rechts nichts mehr.</summary>
    private const double Shore = 40;
    private readonly AppModel model = AppModel.Shared;
    private readonly Dictionary<Page, Control> rows = [];
    private readonly Panel body = new();
    private readonly Border marker = new() { VerticalAlignment = VerticalAlignment.Top, CornerRadius = new(19), BorderThickness = new(1), IsVisible = false };
    private double top = -1;

    public Sidebar()
    {
        Width = Wide;
        // Läuft nach rechts in den Horizont aus, dorthin, wo das Licht steht.
        marker.Background = Tone.Slope(new(0, 0), new(1, 0), (Tone.Hex(0xFFFFFF, .08), 0), (Tone.Hex(0xFFFFFF, .2), .5), (Tone.Hex(0xFFC9A0, .3), 1));
        marker.BorderBrush = Tone.Slope(new(0, 0), new(1, 0), (Tone.Hex(0xFFFFFF, .12), 0), (Tone.Hex(0xFFE3C2, .7), 1));
        body.Children.Add(marker);
        var lists = new Live(Sections, () => string.Join(",", Shown().SelectMany(section => section.Pages)));
        body.Children.Add(Ui.V(0,
            Ui.H(11, new Live(() => new CoreMark(model.IsAnalyzing.Value || model.Guide.IsBusy ? Mood.Searching : Mood.Awake, 34, false), () => model.IsAnalyzing.Value || model.Guide.IsBusy), Ui.Display("Abu Cleaner", 16, Tone.White)).Left().Pad(8, 48, 0, 22).Arrives(),
            lists, Ui.Spacer(), new Live(SpaceCard), new Tap(new Border { Background = Brushes.Transparent, Padding = new(10, 8), Child = Ui.H(10, new Icon("gear", 18, Tone.At(Tone.White, .72)), Ui.Text(L("Settings", "Einstellungen"), 13, Tone.At(Tone.White, .86)).Fill(),
                model.Places.IsDemo ? Ui.Medium("Demo", 11, Tone.Glow) : null) }, () => model.ShowsSettings.Value = true).Says(L("Settings", "Einstellungen")).Pad(0, 8, 0, 0)));
        Child = Ui.Dark(body.Pad(12, 0, Shore, 14));
        LayoutUpdated += (_, _) => Slide(false);
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); model.Page.Changed += Turned; top = -1; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); model.Page.Changed -= Turned; }
    private void Turned() => Avalonia.Threading.Dispatcher.UIThread.Post(() => Slide(true), Avalonia.Threading.DispatcherPriority.Loaded);

    /// <summary>Die Markierung gleitet zum gewählten Bereich. Das Licht am Horizont steht immer auf derselben Höhe, beim Wechsel läuft von dort eine Welle los.</summary>
    private void Slide(bool sends)
    {
        if (!rows.TryGetValue(model.Page.Peek.Home(), out var row) || row.Bounds.Height < 1 || Beacon.Place(row, body) is not { } place) return;
        if (GetValue(LightState.Property) is { Root: { } root } light && Beacon.Place(row, root) is { } frame) { light.Sun = frame.Center.Y; if (sends) light.Send(new(Wide - 14, frame.Center.Y)); }
        if (place.Y == top) return;
        double from = top, to = place.Y; top = to;
        marker.IsVisible = true; marker.Height = place.Height;
        void Put(double y) => marker.Margin = new(0, y, 0, 0);
        if (from >= 0 && !Motion.IsReduced) Motion.Run(this, .34, x => { if (top == to) Put(from + (to - from) * x); }, Motion.Springy); else Put(to);
    }

    /// <summary>Der einfache Modus lässt Bereiche weg, deren Arbeit „Bereinigen“ übernimmt oder die Fachwissen brauchen. Wer über einen Vorschlag dort landet, sieht den Bereich trotzdem.</summary>
    private IEnumerable<(string? Title, Page[] Pages)> Shown() => new (string? Title, Page[] Pages)[] { (null, [Page.Overview, Page.Guide]), (L("Find space", "Platz finden"), [Page.Storage, Page.Duplicates, Page.Apps]), ("PC", [Page.Care, Page.History]) }
        .Select(section => (section.Title, section.Pages.Where(page => page != Page.Care || !model.Settings.SimpleMode.Value || model.Page.Value == Page.Care).ToArray()));

    private Control Sections()
    {
        rows.Clear();
        var list = new StackPanel(); var index = 1;
        foreach (var (title, pages) in Shown())
        {
            if (title is not null) list.Children.Add(Ui.Bold(title, 11, Tone.At(Tone.White, .74)).Pad(10, 18, 0, 6));
            foreach (var page in pages) { var row = new SideRow(page).Pad(0, 0, 0, 3).Arrives(index++); rows[page] = row; list.Children.Add(row); }
        }
        return list;
    }

    // Zustand. Nur Gemessenes: Ohne Suche steht hier nichts.
    internal static (bool IsBusy, long Found) Status(Page page)
    {
        var model = AppModel.Shared;
        return page switch
        {
            // Im geführten Ablauf steht eine eigene Summe auf der Seite, zwei verschiedene Zahlen würden verwirren.
            Page.Guide => (model.Guide.IsBusy || model.Cleanup.IsRunning, model.Guide.Now.Value != GuidedRun.Step.Choose ? 0 : model.VisibleCleanup.Sum(item => item.Bytes)),
            Page.Storage => (model.Storage.IsRunning, 0),
            Page.Duplicates => (model.Duplicates.IsRunning || model.Photos.IsRunning, (model.Duplicates.Value.Value?.Groups ?? []).Sum(group => group.BytesEach * (group.Files.Count - 1))),
            _ => (false, 0),
        };
    }

    /// <summary>Freier Platz auf einen Blick. Ein Klick führt zur Karte.</summary>
    private Control? SpaceCard()
    {
        if (model.Volume.Value is not { } volume) return null;
        var used = volume.Used / (double)Math.Max(1, volume.Total);
        var bar = new Bar(used, brush: used > .9 ? new SolidColorBrush(Tone.Hex(0xFFC98A)) : Tone.Slope(new(0, 0), new(1, 0), (Tone.Hex(0x7F8CFF), 0), (Tone.Hex(0x36D6CC), 1))).Tint(Border.BackgroundProperty, Tone.At(Tone.White, .14));
        var card = new HoverBox(Ui.V(9, Ui.H(5, Ui.Display(volume.Available.Size(), 15, Tone.White), Ui.Text(L("free", "frei"), 12, Tone.At(Tone.White, .72))).Left(), bar));
        return new Tap(card, () => { model.StorageTab.Value = StorageTab.Folders; model.Open(Page.Storage); }).Tip(L($"{volume.Used.Size()} of {volume.Total.Size()} used", $"{volume.Used.Size()} von {volume.Total.Size()} belegt")).Says(L($"{volume.Available.Size()} free of {volume.Total.Size()}", $"{volume.Available.Size()} frei von {volume.Total.Size()}")).Arrives(8);
    }
    private sealed class HoverBox : Border
    {
        public HoverBox(Control child) { Child = child; Padding = new(13); CornerRadius = new(14); BorderThickness = new(1); this.Tint(BorderBrushProperty, Tone.At(Tone.White, .1)); Shade(); }
        private void Shade() => this.Tint(BackgroundProperty, Tone.At(Tone.White, IsPointerOver ? .12 : .07));
        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) { base.OnPropertyChanged(change); if (change.Property == IsPointerOverProperty) Shade(); }
    }
}

/// <summary>Ein Bereich in der Seitenleiste.</summary>
public sealed class SideRow : Tap
{
    private readonly Page page; private readonly AppModel model = AppModel.Shared;
    private readonly Border disc = new() { Width = 28, Height = 28, CornerRadius = new(14), BorderThickness = new(1) };
    private readonly Border sun = new() { CornerRadius = new(14), Margin = new(-1), BoxShadow = new(new BoxShadow { Blur = 12, Color = Tone.Hex(0xFF9F5A, .75) }), Background = Tone.Slope(new(1, 0), new(0, 1), (Tone.Hex(0xFFC27A), 0), (Tone.Hex(0xE8577E), .5), (Tone.Hex(0x7A4DF5), 1)) };
    private readonly Icon icon; private readonly TextBlock title;

    public SideRow(Page page) : base(new Border { Background = Brushes.Transparent, Padding = new(6, 5, 12, 5) }, () => AppModel.Shared.Open(page))
    {
        this.page = page;
        icon = (Icon)new Icon(page.Symbol(), 17, Tone.White).Center(); title = Ui.Medium(page.Title(), 13, Tone.White);
        disc.Child = Ui.Z(sun, icon); sun.Soft(OpacityProperty); disc.Soft(RenderTransformProperty); title.Soft(RenderTransformProperty);
        ((Border)Content!).Child = Ui.H(11, disc, title.Fill(), new Live(State));
        this.Says(page.Title());
        Update();
    }
    private static Control Dot() => new Border { Width = 7, Height = 7, CornerRadius = new(4), VerticalAlignment = VerticalAlignment.Center }.Tint(Border.BackgroundProperty, Tone.Glow).Tip(L("Scanning", "Sucht gerade"));
    private Control? State() => Sidebar.Status(page) switch { { IsBusy: true } => Dot(), { Found: > 0 and var bytes } => Ui.Medium(bytes.ShortSize(), 11, Tone.At(Tone.White, .82)).Tip(L($"found {bytes.Size()}", $"{bytes.Size()} gefunden")), _ => null };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); model.Page.Changed += Update; Update(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); model.Page.Changed -= Update; }
    protected override void Update()
    {
        if (title is null) return;
        base.Update();
        bool isOn = model.Page.Peek.Home() == page, isNear = IsPointerOver && !isOn, moves = isNear && !Motion.IsReduced;
        sun.Opacity = isOn ? 1 : 0; title.FontWeight = isOn ? FontWeight.SemiBold : FontWeight.Medium;
        disc.Tint(Border.BackgroundProperty, Tone.At(Tone.White, isNear ? .16 : 0)).Tint(Border.BorderBrushProperty, Tone.At(Tone.White, isOn ? .45 : 0));
        disc.RenderTransform = TransformOperations.Parse(moves ? "scale(1.1)" : "scale(1)"); title.RenderTransform = TransformOperations.Parse(moves ? "translate(3px,0px)" : "translate(0px,0px)");
    }
}
