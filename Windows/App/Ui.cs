using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;

namespace AbuCleaner.App;

/// <summary>Kurze Bausteine, aus denen alle Flächen bestehen.</summary>
public static class Ui
{
    public static readonly FontFamily Face = new("Segoe UI Variable Text, Segoe UI"), DisplayFace = new("Segoe UI Variable Display, Segoe UI"), Mono = new("Cascadia Mono, Consolas, Menlo");

    // Farben folgen dem Erscheinungsbild der Fläche, auf der etwas liegt.
    public static T Tint<T>(this T control, AvaloniaProperty property, string tone) where T : Control { control[!property] = new DynamicResourceExtension(tone); return control; }

    public static TextBlock Text(string text, double size = 13, string tone = Tone.Ink, FontWeight weight = FontWeight.Normal, bool wraps = false) => new TextBlock
    {
        Text = text, FontSize = size, FontWeight = weight, TextWrapping = wraps ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wraps ? TextTrimming.None : TextTrimming.CharacterEllipsis,
        // Sonst fehlen je nach Schrift die Punkte über „Ü“.
        VerticalAlignment = VerticalAlignment.Center, ClipToBounds = false,
    }.Tint(TextBlock.ForegroundProperty, tone);
    public static TextBlock Bold(string text, double size = 13, string tone = Tone.Ink) => Text(text, size, tone, FontWeight.SemiBold);
    public static TextBlock Medium(string text, double size = 13, string tone = Tone.Ink) => Text(text, size, tone, FontWeight.Medium);
    public static TextBlock Soft(string text, double size = 12, bool wraps = false) => Text(text, size, Tone.InkSoft, wraps: wraps);
    /// <summary>Titel und große Zahlen.</summary>
    public static TextBlock Display(string text, double size, string tone = Tone.Ink) { var block = Text(text, size, tone, FontWeight.SemiBold); block.FontFamily = DisplayFace; return block; }
    /// <summary>Lange Pfade verlieren die Mitte, nicht den Namen am Ende.</summary>
    public static TextBlock AsPath(this TextBlock block) { block.TextTrimming = TextTrimming.PathSegmentEllipsis; return block; }
    public static TextBlock Centered(this TextBlock block) { block.TextAlignment = TextAlignment.Center; block.HorizontalAlignment = HorizontalAlignment.Center; return block; }

    // Anordnung

    private static readonly AttachedProperty<bool> FillsProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Fills", typeof(Ui));
    /// <summary>Bekommt in einer Reihe oder Spalte den ganzen übrigen Platz.</summary>
    public static T Fill<T>(this T control) where T : Control { control.SetValue(FillsProperty, true); return control; }
    public static Control Spacer() => new Panel().Fill();

    public static Grid H(double spacing, params Control?[] children)
    {
        var grid = new Grid { ColumnSpacing = spacing };
        foreach (var child in children)
        {
            if (child is null) continue;
            grid.ColumnDefinitions.Add(new ColumnDefinition(child.GetValue(FillsProperty) ? GridLength.Star : GridLength.Auto));
            Grid.SetColumn(child, grid.Children.Count);
            if (!child.IsSet(Layoutable.VerticalAlignmentProperty)) child.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(child);
        }
        return grid;
    }
    public static Grid V(double spacing, params Control?[] children)
    {
        var grid = new Grid { RowSpacing = spacing };
        foreach (var child in children)
        {
            if (child is null) continue;
            grid.RowDefinitions.Add(new RowDefinition(child.GetValue(FillsProperty) ? GridLength.Star : GridLength.Auto));
            Grid.SetRow(child, grid.Children.Count);
            grid.Children.Add(child);
        }
        return grid;
    }
    /// <summary>Aufeinander.</summary>
    public static Panel Z(params Control?[] children) { var panel = new Panel(); foreach (var child in children) if (child is not null) panel.Children.Add(child); return panel; }

    /// <summary>Alle Teile einer Reihe gleich hoch.</summary>
    public static Grid Stretch(this Grid row) { foreach (var child in row.Children) if (child is not Border { VerticalAlignment: VerticalAlignment.Top }) child.VerticalAlignment = VerticalAlignment.Stretch; return row; }

    /// <summary>Gleich breite Spalten.</summary>
    public static Grid Even(double spacing, params Control[] children)
    {
        foreach (var child in children) { child.Fill(); child.VerticalAlignment = VerticalAlignment.Stretch; }
        return H(spacing, children);
    }

    /// <summary>Zeilen mit Trennlinien. Lange Listen bauen nur, was zu sehen ist.</summary>
    public static Control Rows<T>(IReadOnlyList<T> items, Func<T, Control> row, bool divides = true, double spacing = 0) where T : notnull
    {
        Control Make(int index) => index > 0 && divides ? V(0, Divider(), row(items[index])) : row(items[index]);
        if (items.Count <= 24) { var stack = new StackPanel { Spacing = spacing }; for (var index = 0; index < items.Count; index++) stack.Children.Add(Make(index)); return stack; }
        return new ItemsControl
        {
            ItemsSource = Enumerable.Range(0, items.Count).ToList(),
            ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()),
            ItemTemplate = new FuncDataTemplate<int>((index, _) => new Border { Padding = new(0, 0, 0, spacing), Child = Make(index) }, false),
        };
    }

    public static T Pad<T>(this T control, double left, double top, double right, double bottom) where T : Control { control.Margin = new(left, top, right, bottom); return control; }
    public static T Pad<T>(this T control, double sides, double ends) where T : Control { control.Margin = new(sides, ends); return control; }
    public static T Pad<T>(this T control, double all) where T : Control { control.Margin = new(all); return control; }
    public static T Size<T>(this T control, double? width = null, double? height = null) where T : Control { if (width is { } w) control.Width = w; if (height is { } h) control.Height = h; return control; }
    public static T AtMost<T>(this T control, double width = double.PositiveInfinity, double height = double.PositiveInfinity) where T : Control { control.MaxWidth = width; control.MaxHeight = height; return control; }
    public static T Left<T>(this T control) where T : Control { control.HorizontalAlignment = HorizontalAlignment.Left; return control; }
    public static T Right<T>(this T control) where T : Control { control.HorizontalAlignment = HorizontalAlignment.Right; return control; }
    public static T Center<T>(this T control) where T : Control { control.HorizontalAlignment = HorizontalAlignment.Center; return control; }
    public static T Middle<T>(this T control) where T : Control { control.VerticalAlignment = VerticalAlignment.Center; return control; }
    public static T Top<T>(this T control) where T : Control { control.VerticalAlignment = VerticalAlignment.Top; return control; }
    public static T Bottom<T>(this T control) where T : Control { control.VerticalAlignment = VerticalAlignment.Bottom; return control; }
    public static T Tip<T>(this T control, string? text) where T : Control { if (text is { Length: > 0 }) { ToolTip.SetTip(control, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 }); } return control; }
    public static T Says<T>(this T control, string name) where T : Control { AutomationProperties.SetName(control, name); return control; }
    public static T When<T>(this T control, bool shows) where T : Control { control.IsVisible = shows; return control; }
    /// <summary>Im Dunkeln, egal welches Erscheinungsbild gilt.</summary>
    public static Control Dark(Control child) => new ThemeVariantScope { RequestedThemeVariant = ThemeVariant.Dark, Child = child };

    // Flächen

    public static Control Divider(double inset = 16) => new Border { Height = 1, Margin = new(inset, 0, 0, 0) }.Tint(Border.BackgroundProperty, Tone.Line);

    /// <summary>Glasfläche im Lichtraum: lässt das Licht dahinter durch, oben fängt die Kante es ein.</summary>
    public static Border Card(Control? child, double radius = 18)
    {
        var inside = new Border { ClipToBounds = true, CornerRadius = new(radius - 1), Child = child };
        return new Border { CornerRadius = new(radius), BorderThickness = new(1), Child = inside }
            .Tint(Border.BackgroundProperty, "glassFill").Tint(Border.BorderBrushProperty, "glassEdge").Tint(Border.BoxShadowProperty, "glassShadow");
    }

    public static ScrollViewer Scroll(Control child, bool isSoft = true)
    {
        child.VerticalAlignment = VerticalAlignment.Top;
        var view = new ScrollViewer { Content = child, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        if (isSoft) SoftEdges(view);
        return view;
    }
    /// <summary>Listen laufen oben und unten weich aus, statt an einer Kante abzubrechen.</summary>
    private static void SoftEdges(ScrollViewer view)
    {
        void Mask()
        {
            var height = view.Bounds.Height;
            if (height < 60) { view.OpacityMask = null; return; }
            double up = Math.Min(10, view.Offset.Y) / height, down = Math.Min(22, Math.Max(0, view.Extent.Height - view.Viewport.Height - view.Offset.Y)) / height;
            view.OpacityMask = up + down < .001 ? null : Tone.Blend(true, (up > 0 ? Colors.Transparent : Colors.Black, 0), (Colors.Black, up), (Colors.Black, 1 - down), (down > 0 ? Colors.Transparent : Colors.Black, 1));
        }
        view.ScrollChanged += (_, _) => Mask();
        view.SizeChanged += (_, _) => Mask();
    }

    /// <summary>Kleine Kapsel mit getöntem Grund.</summary>
    public static Control Tag(string text, string tone = Tone.InkSoft) =>
        new Border { CornerRadius = new(9), Padding = new(7, 1, 7, 2), VerticalAlignment = VerticalAlignment.Center, Child = Medium(text, 11, tone) }.Tint(Border.BackgroundProperty, Tone.At(tone, .12));

    public static Control Swatch(Color color, bool hasEdge = false) =>
        new Border { Width = 12, Height = 12, CornerRadius = new(3), Background = new SolidColorBrush(color), BorderThickness = new(hasEdge ? 1 : 0) }.Tint(Border.BorderBrushProperty, Tone.At(Tone.InkSoft, .6));

    /// <summary>Symbol in einer farbigen Scheibe.</summary>
    public static Control Disc(string symbol, double size, double glyph) =>
        new Border { Width = size, Height = size, CornerRadius = new(size / 2), Background = Tone.Action, Child = new Icon(symbol, glyph, Tone.White).Center().Middle() };

    public static Control Busy(double size = 18) => new Spinner { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
}

/// <summary>Knopf ohne eigenes Aussehen. Tastatur und Vorlesen kommen von Avalonia.</summary>
public class Tap : Button
{
    protected override Type StyleKeyOverride => typeof(Tap);
    private bool presses;
    public Tap(Control content, Action? action = null, bool presses = true)
    {
        // Schatten dürfen über den Rand hinaus.
        this.presses = presses; ClipToBounds = false;
        Content = content; Background = Brushes.Transparent; Padding = default; HorizontalContentAlignment = HorizontalAlignment.Stretch; VerticalContentAlignment = VerticalAlignment.Stretch;
        RenderTransformOrigin = RelativePoint.Center;
        Template = new FuncControlTemplate<Tap>((tap, scope) => new Border
        {
            [!Border.BackgroundProperty] = tap[!BackgroundProperty],
            Child = new ContentPresenter
            {
                Name = "PART_ContentPresenter", ClipToBounds = false, [!ContentPresenter.ContentProperty] = tap[!ContentProperty], [!ContentPresenter.PaddingProperty] = tap[!PaddingProperty],
                [!ContentPresenter.HorizontalContentAlignmentProperty] = tap[!HorizontalContentAlignmentProperty], [!ContentPresenter.VerticalContentAlignmentProperty] = tap[!VerticalContentAlignmentProperty],
            }.RegisterInNameScope(scope),
        });
        FocusAdorner = new FuncTemplate<Control>(() => new Border { BorderThickness = new(2), CornerRadius = new(10), Margin = new(-3) }.Tint(Border.BorderBrushProperty, Tone.Accent));
        this.Soft(OpacityProperty, RenderTransformProperty);
        if (action is not null) Click += (_, _) => action();
    }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPressedProperty || change.Property == IsPointerOverProperty || change.Property == IsEffectivelyEnabledProperty) Update();
    }
    protected virtual void Update()
    {
        if (!presses) return;
        Opacity = IsPressed ? .85 : 1;
        RenderTransform = Motion.IsReduced ? null : Avalonia.Media.Transformation.TransformOperations.Parse(IsPressed ? "scale(0.97)" : "scale(1)");
    }
}

/// <summary>Beschrifteter Knopf: die eine Hauptsache in Farbe, alles andere als Glas.</summary>
public sealed class Pill : Tap
{
    public enum Look { Main, Side, Removal }
    private readonly Look look;
    private readonly Border face;
    private readonly TextBlock? label;

    public Pill(string text, Look look, Action action) : this(Ui.Text(text, 13, weight: look == Look.Side ? FontWeight.Medium : FontWeight.SemiBold), look, action) => this.Says(text);
    public Pill(Control content, Look look, Action? action) : base(new Border { CornerRadius = new(17), Child = content }, action)
    {
        this.look = look; label = content as TextBlock;
        face = (Border)Content!;
        face.Padding = look == Look.Side ? new(14, 6, 14, 7) : new(17, 7, 17, 8);
        face.BorderThickness = new(1);
        HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Center;
        face.Soft(OpacityProperty);
        Update();
    }
    protected override void Update()
    {
        if (face is null) return;
        base.Update();
        var isOn = IsEffectivelyEnabled;
        if (look == Look.Side)
        {
            face.Tint(Border.BackgroundProperty, IsPointerOver && isOn ? Tone.Glass : Tone.At(Tone.Glass, .8)).Tint(Border.BorderBrushProperty, Tone.Rim);
            label?.Tint(TextBlock.ForegroundProperty, isOn ? Tone.Ink : Tone.InkSoft);
            face.Opacity = isOn ? 1 : .6;
            return;
        }
        label?.Tint(TextBlock.ForegroundProperty, !isOn ? Tone.InkSoft : look == Look.Removal ? Tone.OnAlert : Tone.White);
        face.ClearValue(Border.BackgroundProperty);
        if (!isOn) { face.Tint(Border.BackgroundProperty, Tone.Line); face.BorderBrush = Brushes.Transparent; face.BoxShadow = default; return; }
        if (look == Look.Removal) face.Tint(Border.BackgroundProperty, Tone.Alert); else face.Background = Tone.Action;
        face.BorderBrush = Tone.Blend(true, (Tone.Hex(0xFFFFFF, .55), 0), (Tone.Hex(0xFFFFFF, .08), 1));
        var light = look == Look.Removal ? 0xB3382Fu : 0x4B55F0u;
        face.BoxShadow = new BoxShadows(IsPointerOver ? new BoxShadow { OffsetY = 5, Blur = 22, Color = Tone.Hex(light, .55) } : new BoxShadow { OffsetY = 3, Blur = 13, Color = Tone.Hex(light, .28) });
        if (!Motion.IsReduced && !IsPressed) RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(IsPointerOver ? "scale(1.03)" : "scale(1)");
    }
}

public static class Buttons
{
    public static Pill Main(string text, Action action, bool isOn = true) => new(text, Pill.Look.Main, action) { IsEnabled = isOn };
    public static Pill Side(string text, Action action, bool isOn = true) => new(text, Pill.Look.Side, action) { IsEnabled = isOn };
    public static Pill Removal(string text, Action action, bool isOn = true) => new(text, Pill.Look.Removal, action) { IsEnabled = isOn };
    /// <summary>Nur ein Symbol, etwa „Im Explorer zeigen“.</summary>
    public static Tap Symbol(string icon, string name, Action action, double size = 15, string tone = Tone.InkSoft) =>
        new Tap(new Border { Background = Brushes.Transparent, Padding = new(3), Child = new Icon(icon, size, tone) }, action) { VerticalAlignment = VerticalAlignment.Center }.Tip(name).Says(name);

    // Eingabe- und Escape-Taste gelten immer für die oberste Fläche.
    internal static readonly AttachedProperty<Key> KeyProperty = AvaloniaProperty.RegisterAttached<Button, Key>("Key", typeof(Buttons));
    public static T Enter<T>(this T button) where T : Button { button.SetValue(KeyProperty, Key.Enter); return button; }
    internal static readonly AttachedProperty<bool> AlsoEscapesProperty = AvaloniaProperty.RegisterAttached<Button, bool>("AlsoEscapes", typeof(Buttons));
    public static T Escape<T>(this T button) where T : Button { button.SetValue(AlsoEscapesProperty, true); return button; }
}

/// <summary>Schalter mit Schieberegler.</summary>
public sealed class Switch : ToggleButton
{
    protected override Type StyleKeyOverride => typeof(Switch);
    public Switch(bool isOn, Action<bool> changed)
    {
        IsChecked = isOn; Focusable = true; VerticalAlignment = VerticalAlignment.Center;
        var knob = new Border { Width = 14, Height = 14, CornerRadius = new(7), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, BoxShadow = new(new BoxShadow { OffsetY = 1, Blur = 3, Color = Tone.Hex(0, .3) }) }.Soft(RenderTransformProperty);
        var track = new Border { Width = 38, Height = 22, CornerRadius = new(11), Padding = new(4), Child = knob };
        void Show()
        {
            var on = IsChecked == true;
            track.ClearValue(Border.BackgroundProperty);
            if (on) track.Background = Tone.Action; else track.Tint(Border.BackgroundProperty, Tone.At(Tone.InkSoft, .45));
            knob.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(on ? "translate(16px,0px)" : "translate(0px,0px)");
        }
        Template = new FuncControlTemplate<Switch>((_, _) => track);
        FocusAdorner = new FuncTemplate<Control>(() => new Border { BorderThickness = new(2), CornerRadius = new(14), Margin = new(-3) }.Tint(Border.BorderBrushProperty, Tone.Accent));
        Show();
        IsCheckedChanged += (_, _) => { Show(); changed(IsChecked == true); };
    }
}

public static class Invisible
{
    /// <summary>Hält den Platz frei, ohne sichtbar oder vorlesbar zu sein.</summary>
    public static T Hidden<T>(this T control) where T : Control { control.Opacity = 0; control.IsHitTestVisible = false; AutomationProperties.SetAccessibilityView(control, AccessibilityView.Raw); return control; }
}
