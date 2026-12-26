using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AbuCleaner.App;

/// <summary>Eigene Symbole auf einem Raster von 24 Punkten, mit runder Linie gezeichnet.</summary>
public sealed class Icon : Control
{
    public static readonly StyledProperty<IBrush?> BrushProperty = AvaloniaProperty.Register<Icon, IBrush?>(nameof(Brush));
    public IBrush? Brush { get => GetValue(BrushProperty); set => SetValue(BrushProperty, value); }
    static Icon() => AffectsRender<Icon>(BrushProperty);
    private readonly Geometry shape;
    private readonly bool isFilled;
    private readonly double weight;

    public Icon(string name, double size, string tone, double weight = 1.7)
    {
        Width = size; Height = size; this.weight = weight; VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        var path = Shapes[name];
        isFilled = path[0] == '#';
        shape = known.TryGetValue(name, out var old) ? old : known[name] = StreamGeometry.Parse(isFilled ? path[1..] : path);
        this.Tint(BrushProperty, tone);
        IsHitTestVisible = false;
    }
    public override void Render(DrawingContext context)
    {
        if (Brush is not { } brush) return;
        var size = Math.Min(Bounds.Width, Bounds.Height);
        using var _ = context.PushTransform(Matrix.CreateScale(size / 24, size / 24) * Matrix.CreateTranslation((Bounds.Width - size) / 2, (Bounds.Height - size) / 2));
        context.DrawGeometry(isFilled ? brush : null, new Pen(brush, isFilled ? .6 : weight, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), shape);
    }

    private static readonly Dictionary<string, Geometry> known = [];
    private static string Ring(double x, double y, double r) => FormattableString.Invariant($"M{x - r},{y} A{r},{r} 0 1 1 {x + r},{y} A{r},{r} 0 1 1 {x - r},{y} Z ");
    private static string Box(double x, double y, double w, double h, double r) => FormattableString.Invariant(
        $"M{x + r},{y} H{x + w - r} A{r},{r} 0 0 1 {x + w},{y + r} V{y + h - r} A{r},{r} 0 0 1 {x + w - r},{y + h} H{x + r} A{r},{r} 0 0 1 {x},{y + h - r} V{y + r} A{r},{r} 0 0 1 {x + r},{y} Z ");
    private static string Spark(double x, double y, double r) => FormattableString.Invariant(
        $"M{x},{y - r} Q{x + r * .18},{y - r * .18} {x + r},{y} Q{x + r * .18},{y + r * .18} {x},{y + r} Q{x - r * .18},{y + r * .18} {x - r},{y} Q{x - r * .18},{y - r * .18} {x},{y - r} Z ");
    private static string Page => "M6,3 H14 L19,8 V21 H6 Z M14,3 V8 H19 ";

    private static readonly Dictionary<string, string> Shapes = new()
    {
        ["home"] = "M4,11 L12,4 L20,11 M6,9.5 V20 H10 V14.5 H14 V20 H18 V9.5",
        ["clean"] = Spark(9.5, 10, 6.5) + Ring(17.5, 17, 2.8) + Ring(18, 6, 1.4),
        ["drive"] = Box(3, 13, 18, 7, 2) + "M4,13.5 L6.8,5 H17.2 L20,13.5 M7,16.5 H7.05 M10.5,16.5 H17",
        ["list"] = "M4,6 L5.5,7.5 L8,4.5 M4,12.5 L5.5,14 L8,11 M4,19 L5.5,20.5 L8,17.5 M11.5,6 H20 M11.5,12.5 H20 M11.5,19 H20",
        ["copies"] = Box(8, 8, 12.5, 12.5, 2.5) + "M16,8 V6 A2.5,2.5 0 0 0 13.5,3.5 H6 A2.5,2.5 0 0 0 3.5,6 V13.5 A2.5,2.5 0 0 0 6,16 H8",
        ["grid"] = Box(3.5, 3.5, 7, 7, 1.8) + Box(13.5, 3.5, 7, 7, 1.8) + Box(3.5, 13.5, 7, 7, 1.8) + Box(13.5, 13.5, 7, 7, 1.8),
        ["wrench"] = "M14.5,6.2 A4.7,4.7 0 0 1 20.6,9.9 A4.7,4.7 0 0 1 14.6,13.6 L8,20.2 A2.1,2.1 0 0 1 4,17.2 L11.1,10.3 A4.7,4.7 0 0 1 15.6,3.6 L13.6,6.2 L15.6,9.2 L18.6,8.6 L20.3,7.4",
        ["history"] = "M4.2,9 A8.3,8.3 0 1 1 3.7,13 M4,4.5 V9.2 H8.7 M12,7.8 V12.4 L15.2,14.4",
        ["gear"] = Ring(12, 12, 3.2) + Ring(12, 12, 6.4) + "M12,5.6 V3 M12,21 V18.4 M5.6,12 H3 M21,12 H18.4 M7.5,7.5 L5.6,5.6 M18.4,18.4 L16.5,16.5 M7.5,16.5 L5.6,18.4 M18.4,5.6 L16.5,7.5",
        ["eye"] = "M2.5,12 Q7,5.5 12,5.5 Q17,5.5 21.5,12 Q17,18.5 12,18.5 Q7,18.5 2.5,12 Z " + Ring(12, 12, 3),
        ["folder"] = "M3.5,7 A1.8,1.8 0 0 1 5.3,5.2 H9.6 L11.8,7.6 H18.7 A1.8,1.8 0 0 1 20.5,9.4 V17 A1.8,1.8 0 0 1 18.7,18.8 H5.3 A1.8,1.8 0 0 1 3.5,17 Z",
        ["right"] = "M9,5 L16,12 L9,19", ["left"] = "M15,5 L8,12 L15,19", ["down"] = "M5,9 L12,16 L19,9",
        ["more"] = "#" + Ring(5.5, 12, 1.4) + Ring(12, 12, 1.4) + Ring(18.5, 12, 1.4),
        ["info"] = Ring(12, 12, 8.8) + "M12,11 V16.5 M12,7.7 V7.8",
        ["warning"] = "M12,4 L21.2,19.5 H2.8 Z M12,10 V14.4 M12,16.9 V17",
        ["undo"] = "M8.5,4.5 L4,9 L8.5,13.5 M4,9 H14.5 A5.2,5.2 0 0 1 14.5,19.5 H9",
        ["check"] = "M4.5,12.5 L9.8,17.8 L19.5,6.8",
        ["shield"] = "M12,3 L19.5,5.8 V11.5 Q19.5,17.6 12,21 Q4.5,17.6 4.5,11.5 V5.8 Z M8.5,12 L11,14.5 L15.6,9.3",
        ["ring"] = Ring(12, 12, 9), ["dot"] = "#" + Ring(12, 12, 9.4), ["dashes"] = "M12,3 A9,9 0 0 1 16.6,4.3 M19.7,7.3 A9,9 0 0 1 21,12 M19.7,16.7 A9,9 0 0 1 16.6,19.7 M12,21 A9,9 0 0 1 7.4,19.7 M4.3,16.7 A9,9 0 0 1 3,12 M4.3,7.3 A9,9 0 0 1 7.4,4.3",
        ["minus"] = "M6.5,12 H17.5", ["close"] = "M6,6 L18,18 M18,6 L6,18",
        ["clock"] = Ring(12, 12, 8.6) + "M12,7 V12.4 L15.6,14.4", ["lock"] = Box(5, 10.5, 14, 10, 2.4) + "M8,10.5 V7.5 A4,4 0 0 1 16,7.5 V10.5 M12,14.5 V16.5",
        ["bulb"] = "M9.2,17 Q9.2,15 7.8,13.6 A6,6 0 1 1 16.2,13.6 Q14.8,15 14.8,17 Z M9.8,20 H14.2",
        ["bolt"] = "M13.2,3 L5.5,13.4 H11.2 L10.6,21 L18.5,10.4 H12.6 Z",
        ["wand"] = "M4,20 L13.5,10.5 " + Spark(17, 7, 4.4) + Spark(7.2, 7, 2.4) + Spark(18.4, 17, 2.4),
        ["box"] = "M12,3 L20,7.2 V16.8 L12,21 L4,16.8 V7.2 Z M4,7.2 L12,11.4 L20,7.2 M12,11.4 V21",
        ["page"] = Page + "M9,12.5 H16 M9,16.5 H14", ["pageclock"] = "M12,20.5 H5.5 V3.5 H13 L17.5,8 V10.5 M13,3.5 V8 H17.5 " + Ring(17.2, 17, 4.2) + "M17.2,14.8 V17.2 L18.8,18.2",
        ["pages"] = "M8.5,3 H15 L19.5,7.5 V17 H8.5 Z M15,3 V7.5 H19.5 M5,7 V20.5 H15.5",
        ["hourglass"] = "M6,3.5 H18 M6,20.5 H18 M7.5,3.5 V7 Q7.5,9 12,12 Q16.5,9 16.5,7 V3.5 M7.5,20.5 V17 Q7.5,15 12,12 Q16.5,15 16.5,17 V20.5",
        ["download"] = "M12,4 V15 M7.5,10.8 L12,15.3 L16.5,10.8 M4.5,19.5 H19.5", ["hammer"] = "M13.5,9.5 L5.4,17.6 A1.9,1.9 0 0 0 8.1,20.3 L16.2,12.2 M9.5,5.6 Q13,2.6 16.6,5.2 L20.8,9.4 L17.6,12.6 L12.5,7.4 Z",
        ["power"] = "M12,3.5 V12 M7,6.6 A8,8 0 1 0 17,6.6", ["disc"] = Ring(12, 12, 8.8) + Ring(12, 12, 2.6),
        ["trash"] = "M4.5,6.5 H19.5 M9,6.5 V4 H15 V6.5 M6.3,6.5 L7.2,20 H16.8 L17.7,6.5 M10.2,10.5 V16 M13.8,10.5 V16",
        ["window"] = Box(3.5, 4.5, 17, 15, 2.4) + "M3.5,9 H20.5", ["windowx"] = Box(3.5, 4.5, 17, 15, 2.4) + "M9.5,9.5 L14.5,14.5 M14.5,9.5 L9.5,14.5",
        ["search"] = Ring(10.5, 10.5, 6.3) + "M15.3,15.3 L20,20", ["play"] = Ring(12, 12, 8.8) + "M10,8.4 L15.8,12 L10,15.6 Z",
        ["cpu"] = Box(6.5, 6.5, 11, 11, 2) + "M9.5,6.5 V3.5 M14.5,6.5 V3.5 M9.5,20.5 V17.5 M14.5,20.5 V17.5 M6.5,9.5 H3.5 M6.5,14.5 H3.5 M20.5,9.5 H17.5 M20.5,14.5 H17.5 " + Box(10, 10, 4, 4, .8),
        ["network"] = "M8,19 V5 M4.5,8.5 L8,5 L11.5,8.5 M16,5 V19 M12.5,15.5 L16,19 L19.5,15.5",
        ["battery"] = Box(2.5, 7.5, 16.5, 9, 2.4) + "M21.5,10.8 V13.2 M5.5,10.5 V13.5 M8.5,10.5 V13.5", ["charging"] = Box(2.5, 7.5, 16.5, 9, 2.4) + "M21.5,10.8 V13.2 M11.6,9 L9,12.4 H12.4 L9.9,15.4",
        ["contrast"] = Ring(12, 12, 8.8) + "M12,3.2 V20.8 M12,7.5 H18.6 M12,12 H20.8 M12,16.5 H18.6", ["tray"] = Box(3, 5, 18, 14, 2.4) + "M3,15 H21 M16.5,17 H18.2",
        ["bell"] = "M6,16.5 V11 A6,6 0 0 1 18,11 V16.5 L19.5,18 H4.5 Z M10,20.5 H14", ["star"] = Spark(12, 12, 9), ["stars"] = Spark(9.5, 13, 6.4) + Spark(17.8, 6, 3.4),
        ["offline"] = "M3.5,9.5 A13,13 0 0 1 9,6.4 M14,6.1 A13,13 0 0 1 20.5,9.5 M7,13.4 A8,8 0 0 1 10.5,11.4 M15,12 A8,8 0 0 1 17,13.4 M12,17.8 V17.9 M4,3.5 L20,20.5",
        ["wifi"] = "M3.5,9.5 A13,13 0 0 1 20.5,9.5 M7,13.4 A8,8 0 0 1 17,13.4 M12,17.8 V17.9", ["wifialert"] = "M3,9.5 A12,12 0 0 1 16,6.6 M6.5,13.4 A7.4,7.4 0 0 1 14.5,11.4 M10.6,17.8 V17.9 M19,8.5 V15 M19,18.4 V18.5",
        ["hotspot"] = Ring(12, 12, 1.6) + "M8.3,15.7 A5.2,5.2 0 0 1 8.3,8.3 M15.7,8.3 A5.2,5.2 0 0 1 15.7,15.7 M5.3,18.7 A9.4,9.4 0 0 1 5.3,5.3 M18.7,5.3 A9.4,9.4 0 0 1 18.7,18.7",
        ["gauge"] = "M5.2,18.2 A8.8,8.8 0 1 1 18.8,18.2 M12,13 L15.6,8.8 " + Ring(12, 13, 1.1), ["arrowdown"] = "M12,4.5 V19 M6.5,13.5 L12,19 L17.5,13.5", ["arrowup"] = "M12,19.5 V5 M6.5,10.5 L12,5 L17.5,10.5",
        ["cable"] = Box(6.5, 9, 11, 7, 1.8) + "M9,9 V4.5 M15,9 V4.5 M12,16 V21",
        ["moon"] = "M19.5,14.5 A8.3,8.3 0 1 1 10.5,4 A6.6,6.6 0 0 0 19.5,14.5 Z " + Spark(17.4, 6, 2.6), ["layers"] = "M12,3.5 L20.5,8 L12,12.5 L3.5,8 Z M3.5,12.2 L12,16.7 L20.5,12.2 M3.5,16.2 L12,20.7 L20.5,16.2",
        ["pointer"] = "M8,8 L19.5,12 L14.4,14.4 L12,19.5 Z M4,8 H4.1 M5.2,4.8 L5.3,4.9 M8.4,3.6 V3.7", ["photo"] = Box(3.5, 5, 17, 14, 2.4) + "M4,16.5 L9,11.5 L13,15.5 L15.5,13 L20,17.2 " + Ring(15.4, 9, 1.3),
        ["choose"] = Ring(12, 12, 3.4) + "M12,3.5 V6 M12,18 V20.5 M3.5,12 H6 M18,12 H20.5", ["globe"] = Ring(12, 12, 8.8) + "M3.4,12 H20.6 M12,3.2 Q16.2,7.6 16.2,12 Q16.2,16.4 12,20.8 Q7.8,16.4 7.8,12 Q7.8,7.6 12,3.2",
        ["bag"] = "M5.5,8.5 H18.5 L19.5,20.5 H4.5 Z M8.8,8.5 V7.2 A3.2,3.2 0 0 1 15.2,7.2 V8.5", ["brush"] = "M19.5,3.8 Q20.8,5 19.6,6.8 L12.4,14.6 L9.4,11.6 L17.2,4.4 Q18.4,3.2 19.5,3.8 Z M8.2,13 Q5,13.4 5.2,16.6 Q5.2,18.8 3.6,19.8 Q9.6,21.2 11,16 Z",
        ["ram"] = Box(2.5, 7, 19, 9.5, 1.6) + "M6,16.5 V19 M10,16.5 V19 M14,16.5 V19 M18,16.5 V19 M7,10.2 V13.2 M12,10.2 V13.2 M17,10.2 V13.2", ["file"] = Page,
    };
}
