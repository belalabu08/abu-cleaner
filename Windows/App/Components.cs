using AbuCleaner.Core;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace AbuCleaner.App;

/// <summary>Bausteine, die mehrere Bereiche gemeinsam nutzen.</summary>
public static class Parts
{
    private static AppModel Model => AppModel.Shared;

    /// <summary>Kopf jedes Bereichs: links Titel und wofür er da ist, rechts was die ganze Suche betrifft. Überall gleich hoch.</summary>
    public static Control Header(string title, string text, params Control?[] trailing) =>
        Ui.H(24, Ui.V(4, Ui.Display(title, 27), Ui.Soft(text, 13)).Middle().Fill(), Ui.H(10, trailing)).Size(height: 54).Pad(32, 34, 32, 16);

    /// <summary>Zweite Zeile, immer an derselben Stelle: links die Ansichten des Bereichs, rechts was gerade zu sehen ist.</summary>
    public static Control SubBar(Control leading, params Control?[] trailing) => Ui.H(14, leading, Ui.Spacer(), Ui.H(14, trailing)).Size(height: 34).Pad(32, 0, 32, 16);

    /// <summary>Ruhiger Platzhalter für Start, leere Ergebnisse und Fehler.</summary>
    public static Control Message(string title, string? text = null, Mood mood = Mood.Awake, string? symbol = null, params Control?[] actions) =>
        new Border
        {
            Padding = new(32),
            Child = Ui.V(14, symbol is not null ? new Icon(symbol, 38, Tone.Alert, 1.3).Center() : new Stage(mood, 148).Pad(0, 40, 0, 34),
                Ui.Display(title, 22).Centered().Arrives(1), text is null ? null : Ui.Soft(text, 13, true).Centered().AtMost(380).Arrives(2), Ui.H(10, actions).Center().Pad(0, 6, 0, 0).Arrives(3)).Middle(),
        };

    /// <summary>Zeigt je nach Zustand eines Suchlaufs Start, Fortschritt, Fehler oder Ergebnis.</summary>
    public static Control Results<T>(Scan<T> scan, string progress, Action restart, Func<Control> idle, Func<T, Control> done) where T : class => new Live(() => scan.State.Value switch
    {
        ScanState.Running => Progress(scan.Meter, progress, scan.Cancel),
        ScanState.Failed => Message(L("Scan cancelled", "Suche abgebrochen"), scan.Problem, symbol: "warning", actions: Buttons.Main(L("Search again", "Erneut suchen"), restart)),
        ScanState.Done when scan.Value.Value is { } value => done(value),
        _ => idle(),
    }, () => (scan.State.Value, scan.Meter), new(0, 14));

    public static Control Progress(ScanMeter meter, string title, Action cancel)
    {
        var phase = Ui.Display(title, 20).Centered(); var files = Ui.Soft("", 13).Centered(); var bar = new Bar(0, 280, isLive: true).Center();
        var ticker = new Ticker(.15, () =>
        {
            var now = meter.Now;
            phase.Text = now.Phase?.Text ?? title; files.Text = now.Files.Counted(L("file", "Datei"), L("files", "Dateien"));
            bar.Opacity = now.Fraction is null ? 0 : 1; bar.Share = now.Fraction ?? 0;
        });
        return new NightStage(Ui.Z(ticker, Ui.V(14, new Stage(Mood.Searching, 170, false).Pad(0, 40, 0, 28), bar, phase, files, Buttons.Side(L("Cancel", "Abbrechen"), cancel).Escape().Center()).Middle().Pad(32))).Pad(32, 0, 32, 28);
    }

    public static Control Notice(string text, string symbol = "info", string tone = Tone.Accent, params Control?[] actions) =>
        new Border { CornerRadius = new(14), Child = new Border { CornerRadius = new(14), BorderThickness = new(1), Padding = new(14, 9, 10, 9), Child = Ui.H(12, new Icon(symbol, 17, tone), Ui.Text(text, 12, wraps: true).Fill(), Ui.H(8, actions)) }
            .Tint(Border.BackgroundProperty, Tone.At(tone, .1)).Tint(Border.BorderBrushProperty, Tone.At(tone, .22)) }.Tint(Border.BackgroundProperty, Tone.At(Tone.Glass, .6));

    public static Control RiskBadge(Risk risk, bool isCompact = false)
    {
        var tone = Tone.RiskTone(risk);
        return Ui.H(4, new Icon(risk switch { Risk.Low => "shield", Risk.Medium => "info", _ => "warning" }, 14, tone), isCompact ? null : Ui.Medium(risk.Title(), 11, tone)).Tip($"{risk.Title()}: {risk.Text()}").Says(risk.Title());
    }

    public static TextBlock SectionTitle(string text) => Ui.Bold(text, 14);

    /// <summary>Zählt einmal hoch und bleibt dann beim echten Wert.</summary>
    public static TextBlock CountUp(long value, double size, string tone = Tone.Ink, Func<long, string>? format = null)
    {
        format ??= bytes => bytes.Size();
        var text = Ui.Display(format(value), size, tone).Says(format(value));
        if (Motion.Arriving && !Motion.IsStill && !Motion.IsReduced)
            text.AttachedToVisualTree += (_, _) => Motion.Run(text, .8, x => text.Text = format(x >= 1 ? value : (long)(value * x)));
        return text;
    }

    /// <summary>Fußleiste mit Auswahl und Weg zur Bestätigung. Alles, was die Auswahl betrifft, steht hier und nur hier.</summary>
    public static Control ActionBar(int count, long bytes, Action action, string? note = null, string? button = null, params Control?[] extra) => Bottom(Ui.H(16,
        count == 0 ? Ui.Soft(L("Nothing selected", "Nichts ausgewählt"), 13) : Ui.H(16, Ui.Display(bytes.Size(), 16), Ui.Soft(L($"{count.ToString("N0", Culture)} selected", $"{count.ToString("N0", Culture)} ausgewählt"), 13), note is null ? null : Ui.Soft(note)),
        Ui.Spacer(), Ui.H(10, extra), Buttons.Main(button ?? L("Remove…", "Entfernen …"), action, count > 0)));
    /// <summary>Schwebende Leiste am unteren Rand.</summary>
    public static Control Bottom(Control child) { var card = Ui.Card(child, 24); ((Border)card.Child!).Padding = new(22, 11, 14, 11); return card.Pad(32, 4, 32, 20); }

    public static Control FileButtons(string path, string title) => Ui.H(4,
        Fs.IsFolder(path) ? null : Buttons.Symbol("eye", L($"Preview {title}", $"{title} ansehen"), () => Model.Preview.Value = path), Buttons.Symbol("folder", L($"Show {title} in Explorer", $"{title} im Explorer zeigen"), () => SystemBridge.Reveal(path)));

    /// <summary>Symbol wie im Explorer. Bis es geladen ist, steht dort ein einfaches.</summary>
    public static Control FileIcon(string path, double size = 28)
    {
        var panel = new Panel { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new Icon(Fs.IsFolder(path) ? "folder" : "file", size * .8, Tone.InkSoft, 1.3).Center());
        async void Load(object? sender, VisualTreeAttachmentEventArgs e)
        {
            panel.AttachedToVisualTree -= Load;
            if (await SystemBridge.IconOf(path) is { } picture) { panel.Children.Clear(); panel.Children.Add(new Image { Source = picture, Width = Math.Min(size, 28), Height = Math.Min(size, 28) }); }
        }
        panel.AttachedToVisualTree += Load;
        return panel;
    }

    /// <summary>Aufklappbare Gruppe mit Haken für alles darin. In allen Aufräumlisten gleich, damit zugeklappt alles auf einen Blick passt.</summary>
    public static Control GroupHead(string symbol, string title, string text, int count, long bytes, int chosen, State<bool> isOpen, Action toggle, Func<Explanation>? about = null, string? hint = null, params Control?[] tags)
    {
        var some = count.Counted(L("item", "Objekt"), L("items", "Objekte"));
        var check = new Tap(new Icon(chosen == 0 ? "ring" : "dot", 20, chosen == 0 ? Tone.InkSoft : Tone.Accent).Center(), toggle).Says(L($"Select {title}, {(chosen == 0 ? L("not selected", "nicht ausgewählt") : chosen == count ? L("selected", "ausgewählt") : L("partly selected", "teilweise ausgewählt"))}", $"{title} auswählen, {(chosen == 0 ? L("not selected", "nicht ausgewählt") : chosen == count ? L("selected", "ausgewählt") : L("partly selected", "teilweise ausgewählt"))}"));
        if (chosen > 0) check.Content = Ui.Z(new Icon("dot", 20, Tone.Accent), new Icon(chosen == count ? "check" : "minus", 12, Tone.Card, 3).Center());
        var arrow = new OpenArrow(isOpen);
        var open = new Tap(Ui.H(14, new Icon(symbol, 20, Tone.Accent).Size(26), Ui.V(3, Ui.H(8, [Ui.Bold(title, 14), .. tags]).Left(), Ui.Soft(text).Tip(hint)).Fill(), Ui.Soft(some), Ui.Bold(bytes.Size(), 14).Size(84).AlignEnd(), arrow),
            () => isOpen.Value = !isOpen.Peek, false).Says(L($"{title}, {some}, {bytes.Size()}, {(isOpen.Peek ? L("collapse", "zuklappen") : L("expand", "aufklappen"))} details", $"{title}, {some}, {bytes.Size()}, Einzelheiten {(isOpen.Peek ? L("collapse", "zuklappen") : L("expand", "aufklappen"))}"));
        return new HoverRow(Ui.H(14, check, open.Fill(), about is null ? null : new AboutButton(title, null, about))) { Padding = new(18, 12) };
    }
    public static TextBlock AlignEnd(this TextBlock block) { block.TextAlignment = TextAlignment.Right; return block; }

    /// <summary>Klickbare Karte, die unter dem Zeiger aufleuchtet.</summary>
    public static Tap CardButton(Control content, Action action, double radius = 18) => new Tap(new Spotlight(content, radius), action);
}

/// <summary>Pfeil einer aufklappbaren Zeile.</summary>
public sealed class OpenArrow : Decorator
{
    private readonly State<bool> isOpen; private readonly Icon arrow = new Icon("right", 12, Tone.InkSoft, 2.4).Soft(RenderTransformProperty);
    public OpenArrow(State<bool> isOpen) { this.isOpen = isOpen; Child = arrow; VerticalAlignment = VerticalAlignment.Center; Turn(); }
    private void Turn() => arrow.RenderTransform = TransformOperations.Parse(isOpen.Peek ? "rotate(90deg)" : "rotate(0deg)");
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); isOpen.Changed += Turn; Turn(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); isOpen.Changed -= Turn; }
}

/// <summary>Zeigt die erste Fassung, die in die Breite passt.</summary>
public sealed class FirstFitting : Panel
{
    public FirstFitting(params Control?[] versions) { foreach (var version in versions) if (version is not null) Children.Add(version); }
    private int chosen;
    protected override Size MeasureOverride(Size available)
    {
        for (chosen = 0; chosen < Children.Count; chosen++)
        {
            Children[chosen].Measure(new(double.PositiveInfinity, available.Height));
            if (Children[chosen].DesiredSize.Width <= available.Width || chosen == Children.Count - 1) break;
        }
        Children[chosen].Measure(available);
        return Children[chosen].DesiredSize;
    }
    protected override Size ArrangeOverride(Size size)
    {
        for (var index = 0; index < Children.Count; index++) { var on = index == chosen; Children[index].Opacity = on ? 1 : 0; Children[index].IsEnabled = on; Children[index].Arrange(on ? new(size) : default); }
        return size;
    }
}

/// <summary>Ruft in festen Abständen etwas auf, solange es zu sehen ist.</summary>
public sealed class Ticker : Control
{
    private readonly DispatcherTimer timer; private readonly Action tick;
    public Ticker(double seconds, Action tick) { this.tick = tick; IsHitTestVisible = false; timer = new() { Interval = TimeSpan.FromSeconds(seconds) }; timer.Tick += (_, _) => tick(); }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); tick(); timer.Start(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); timer.Stop(); }
}

/// <summary>Dünner Anteilsbalken.</summary>
public sealed class Bar : Border
{
    private readonly Border fill = new() { CornerRadius = new(3), HorizontalAlignment = HorizontalAlignment.Left };
    public Bar(double share, double? width = null, IBrush? brush = null, bool isLive = false)
    {
        Height = 6; CornerRadius = new(3); Child = fill; VerticalAlignment = VerticalAlignment.Center; this.Tint(BackgroundProperty, Tone.At(Tone.Line, .7));
        if (width is { } fixedWidth) Width = fixedWidth;
        if (brush is not null) fill.Background = brush; else fill.Tint(BackgroundProperty, Tone.Bar);
        Share = share;
        var grows = !isLive && Motion.Arriving && !Motion.IsReduced && !Motion.IsStill; var grown = grows ? 0.0 : 1;
        SizeChanged += (_, _) => Fit();
        AttachedToVisualTree += (_, _) => { if (grows) Motion.Run(this, .7, x => { grown = x; Fit(); }); };
        fit = () => fill.Width = Math.Max(3, Bounds.Width * Math.Clamp(Share, 0, 1) * grown);
    }
    private readonly Action? fit;
    private void Fit() => fit?.Invoke();
    public double Share { get; set { field = value; Fit(); } }
}

/// <summary>Zeile, die sich unter dem Zeiger leicht tönt.</summary>
public class HoverRow : Border
{
    protected bool IsMarked;
    public HoverRow(Control child) { Child = child; Shade(); }
    protected void Shade() => this.Tint(BackgroundProperty, Tone.At(Tone.Accent, IsMarked ? .09 : IsPointerOver ? .05 : 0));
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) { base.OnPropertyChanged(change); if (change.Property == IsPointerOverProperty) Shade(); }
}

/// <summary>Haken zum Auswählen.</summary>
public sealed class Check : ToggleButton
{
    protected override Type StyleKeyOverride => typeof(Check);
    public Check(bool isOn, string name, Action<bool> changed)
    {
        IsChecked = isOn; VerticalAlignment = VerticalAlignment.Center; this.Says(name);
        var mark = new Icon("check", 12, Tone.Card, 3).Center(); var box = new Border { Width = 18, Height = 18, CornerRadius = new(5), BorderThickness = new(1.5), Child = mark };
        void Show()
        {
            var on = IsChecked == true;
            mark.IsVisible = on; box.Tint(Border.BackgroundProperty, on ? Tone.Accent : Tone.At(Tone.Glass, .9)).Tint(Border.BorderBrushProperty, on ? Tone.Accent : Tone.At(Tone.InkSoft, .7));
        }
        Template = new FuncControlTemplate<Check>((_, _) => new Border { Background = Brushes.Transparent, Padding = new(2), Child = box });
        FocusAdorner = new FuncTemplate<Control>(() => new Border { BorderThickness = new(2), CornerRadius = new(8), Margin = new(-2) }.Tint(Border.BorderBrushProperty, Tone.Accent));
        Show();
        IsCheckedChanged += (_, _) => { Show(); changed(IsChecked == true); };
    }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) { base.OnPropertyChanged(change); if (change.Property == IsEffectivelyEnabledProperty) Opacity = IsEffectivelyEnabled ? 1 : .4; }
}

/// <summary>Eine auswählbare Zeile mit Symbol, Ort, Größe und Vorschau. Hört selbst auf die Auswahl, damit lange Listen ruhig bleiben.</summary>
public sealed class SelectRow : HoverRow
{
    private readonly Picks picks; private readonly string path; private readonly Check check; private readonly Control buttons;
    public SelectRow(Picks picks, string path, string title, long bytes, string? detail = null, bool isLocked = false, Func<Explanation>? about = null, Func<bool>? isLockedNow = null, params Control?[] tags) : base(new Panel())
    {
        this.picks = picks; this.path = path; Padding = new(16, 8);
        check = new Check(picks.Has(path), L($"Select {title}", $"{title} auswählen"), on => picks.Set(path, on)) { IsEnabled = !isLocked };
        buttons = Parts.FileButtons(path, title); buttons.Opacity = .4; buttons.Soft(OpacityProperty);
        Child = Ui.H(12, check, Parts.FileIcon(path), Ui.V(2, Ui.Medium(title), Ui.Soft(detail ?? AppModel.Shared.Places.Short(path), 11).AsPath().Tip(path)).Fill(), Ui.H(8, tags), Ui.Text(bytes.Size()).Size(78).AlignEnd(),
            Ui.H(4, about is null ? null : new AboutButton(title, path, about), buttons).Size(about is null ? 50 : 74));
        Tapped += (_, e) => { if (check.IsEffectivelyEnabled && !(e.Source as Visual).IsInside<Button>()) picks.Set(path, !picks.Has(path)); };
        void Look() { if (isLockedNow is not null) check.IsEnabled = !isLockedNow(); if (check.IsChecked != picks.Has(path)) check.IsChecked = picks.Has(path); if (IsMarked != picks.Has(path)) { IsMarked = picks.Has(path); Shade(); } }
        look = Look; Look();
    }
    private readonly Action look;
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); picks.Changed += look; look(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); picks.Changed -= look; }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) { base.OnPropertyChanged(change); if (change.Property == IsPointerOverProperty && buttons is not null) buttons.Opacity = IsPointerOver ? 1 : .4; }
}

public static class Tree
{
    public static bool IsInside<T>(this Visual? visual) where T : Visual { for (; visual is not null; visual = Avalonia.VisualTree.VisualExtensions.GetVisualParent(visual)) if (visual is T) return true; return false; }
}

/// <summary>Umschalter zwischen verwandten Ansichten eines Bereichs. Die Markierung gleitet mit.</summary>
public sealed class TabPicker<T> : Border where T : struct, Enum
{
    private readonly State<T> selection; private readonly List<(T Value, Tap Button, TextBlock Text)> tabs = [];
    private readonly Border marker = new() { CornerRadius = new(15), HorizontalAlignment = HorizontalAlignment.Left, BoxShadow = new(new BoxShadow { OffsetY = 2, Blur = 8, Color = Tone.Hex(0x2A2E90, .28) }) };
    private Rect at;
    public TabPicker(State<T> selection, params (T Value, string Name)[] options)
    {
        this.selection = selection; CornerRadius = new(18); BorderThickness = new(1); Padding = new(2); HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Center;
        this.Tint(BackgroundProperty, Tone.At(Tone.Glass, .75)).Tint(BorderBrushProperty, Tone.Rim).Says(L("View", "Ansicht"));
        marker.Tint(BackgroundProperty, Tone.Raised);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var (value, name) in options)
        {
            // Die fette Schrift bestimmt die Breite, sonst zuckt die Reihe beim Wechsel.
            var text = Ui.Medium(name).Centered(); var tap = new Tap(new Border { Background = Brushes.Transparent, Padding = new(14, 4, 14, 6), Child = Ui.Z(Ui.Bold(name).When(true).Hidden(), text) }, () => selection.Value = value, false).Says(name);
            tabs.Add((value, tap, text)); row.Children.Add(tap);
        }
        Child = Ui.Z(marker, row);
        LayoutUpdated += (_, _) => Slide(false);
    }
    private void Changed() { Show(); Slide(true); }
    private void Show() { foreach (var (value, _, text) in tabs) { var on = value.Equals(selection.Peek); text.FontWeight = on ? FontWeight.SemiBold : FontWeight.Medium; text.Tint(TextBlock.ForegroundProperty, on ? Tone.Ink : Tone.InkSoft); } }
    private void Slide(bool moves)
    {
        if (tabs.FirstOrDefault(tab => tab.Value.Equals(selection.Peek)).Button is not { Bounds: { Width: > 1 } to }) return;
        if (to == at && !moves) return;
        var from = at; at = to; marker.Height = to.Height;
        void Put(double x, double width) { marker.Margin = new(x, 0, 0, 0); marker.Width = width; }
        if (moves && from.Width > 1 && !Motion.IsReduced) Motion.Run(this, .34, x => { if (at == to) Put(from.X + (to.X - from.X) * x, Math.Max(0, from.Width + (to.Width - from.Width) * x)); }, Motion.Springy); else Put(to.X, to.Width);
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); selection.Changed += Changed; Show(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); selection.Changed -= Changed; }
}

/// <summary>Leuchtet unter dem Zeiger auf. Für Karten, die man anklicken kann.</summary>
public sealed class Spotlight : Panel
{
    private readonly Border light = new() { Opacity = 0, IsHitTestVisible = false, BorderThickness = new(1.5) };
    public Spotlight(Control child, double radius)
    {
        light.CornerRadius = new(radius); light.Soft(OpacityProperty);
        Children.Add(child); Children.Add(light);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = e.GetPosition(this); var isDark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        RadialGradientBrush Glow(uint color, double strength, double reach) => new()
        {
            Center = new(at, RelativeUnit.Absolute), GradientOrigin = new(at, RelativeUnit.Absolute), RadiusX = new(reach, RelativeUnit.Absolute), RadiusY = new(reach, RelativeUnit.Absolute),
            GradientStops = { new(Tone.Hex(color, strength), 0), new(Tone.Hex(color, 0), 1) },
        };
        light.Background = Glow(0x7A86FF, isDark ? .24 : .13, 210); light.BorderBrush = Glow(isDark ? 0xC9D2FFu : 0x5A63F0u, .95, 190); light.Opacity = 1;
    }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); light.Opacity = 0; }
}

/// <summary>Kleines „i“ neben einem Eintrag. Erst ein Klick erklärt, was dahintersteckt.</summary>
public sealed class AboutButton : Tap
{
    public AboutButton(string title, string? path, Func<Explanation> about) : base(new Border { Background = Brushes.Transparent, Padding = new(3), Child = new Icon("info", 15, Tone.InkSoft) })
    {
        VerticalAlignment = VerticalAlignment.Center; this.Tip(L("What is this?", "Was ist das?")).Says(L($"About {title}", $"Was ist {title}?"));
        Click += (_, _) =>
        {
            var flyout = new Flyout { Content = AboutCard(title, path, about()), Placement = PlacementMode.Bottom };
            flyout.FlyoutPresenterTheme = Plain;
            flyout.ShowAt(this);
        };
    }
    private static Avalonia.Styling.ControlTheme Plain { get; } = new(typeof(FlyoutPresenter))
    {
        Setters =
        {
            new Avalonia.Styling.Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<FlyoutPresenter>((presenter, scope) => new Border
            {
                Margin = new(10), CornerRadius = new(14), BorderThickness = new(1), BoxShadow = new(new BoxShadow { OffsetY = 5, Blur = 16, Color = Tone.Hex(0x0A0B20, .3) }),
                Child = new Avalonia.Controls.Presenters.ContentPresenter { Name = "PART_ContentPresenter", [!Avalonia.Controls.Presenters.ContentPresenter.ContentProperty] = presenter[!ContentControl.ContentProperty] }.RegisterInNameScope(scope),
            }.Tint(BackgroundProperty, Tone.Card).Tint(BorderBrushProperty, Tone.Line))),
        },
    };

    public static Control AboutCard(string title, string? path, Explanation about)
    {
        static Control Part(string head, string text) => Ui.V(3, Ui.Bold(head, 11, Tone.Accent), Ui.Text(text, 12, wraps: true));
        var peek = new State<ContentPeek?>(null); var isPeeking = new State<bool>(false);
        if (path is not null && Fs.IsFolder(path)) Read(path);
        async void Read(string folder)
        {
            isPeeking.Value = true;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try { peek.Value = await Task.Run(() => ContentPeek.Read(folder, 3, limit.Token)); } catch (Exception) { }
            isPeeking.Value = false;
        }
        Control? Contents()
        {
            if (!isPeeking.Value && peek.Value?.Parts.Count is null or 0) return null;
            var inside = new StackPanel { Spacing = 5 };
            if (peek.Value is { } found)
            {
                foreach (var (name, bytes) in found.Parts) inside.Children.Add(Ui.H(10, Ui.Text(name, 11).Fill(), Ui.Text(bytes.Size(), 11)));
                inside.Children.Add(Ui.Soft((found.Others > 0 ? found.Others.Counted(L("more item", "weiterer Eintrag"), L("more items", "weitere Einträge")) + ", " : "") + found.Files.Counted(L("file", "Datei"), L("files", "Dateien")) + L(" in total", " insgesamt"), 11));
            }
            else inside.Children.Add(Ui.Soft(L("Reading contents…", "Inhalt wird gelesen …"), 11));
            return new Border { Padding = new(10), CornerRadius = new(9), Margin = new(0, 14, 0, 0), Child = inside }.Tint(BackgroundProperty, Tone.At(Tone.Accent, .08));
        }
        return new Border
        {
            Width = 330, Padding = new(18),
            Child = Ui.V(14, Ui.V(3, Ui.Text(title, 14, Tone.Ink, FontWeight.SemiBold, true), path is null ? null : Ui.Soft(AppModel.Shared.Places.Short(path), 11, true).Tip(path)),
                Ui.V(0, Part(L("What is this?", "Was ist das?"), about.What), new Live(Contents)), Part(L("What happens if I delete it?", "Was passiert beim Löschen?"), about.Effect),
                about.Warning is null ? null : Ui.H(8, new Icon("warning", 15, about.IsFinal ? Tone.Alert : Tone.Caution).Top(), Ui.Text(about.Warning, 12, wraps: true).Fill()),
                about.IsFinal ? null : Ui.V(12, Ui.Divider(0), Ui.H(8, new Icon("undo", 13, Tone.InkSoft).Top(), Ui.Soft(L("Goes to the Recycle Bin first. Until you empty it, you can restore this, as long as nothing new has taken its old place.", "Kommt zuerst in den Papierkorb. Bis der geleert ist, kannst du es zurückholen, solange am alten Ort nichts Neues liegt."), 11, true).Fill()))),
        };
    }
}
