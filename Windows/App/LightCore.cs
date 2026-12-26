using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace AbuCleaner.App;

/// <summary>Das Zeichen von Abu Cleaner: ein Lichtkern in einer offenen Bahn. Eine Zeichnung für Programmsymbol, Oberfläche und Infobereich.</summary>
public static class LightCore
{
    public static SKColor Rgb(uint value, double alpha = 1) => new((byte)(value >> 16), (byte)(value >> 8), (byte)value, (byte)Math.Round(alpha * 255));

    /// <summary><paramref name="closing"/> schließt die Bahn: 0 ist das Zeichen, 1 fast ein voller Kreis.</summary>
    public static void Mark(SKCanvas canvas, SKPoint center, float size, double closing = 0, bool isDetailed = true)
    {
        Orbit(canvas, center, size, closing, isDetailed);
        if (isDetailed) { Track(0, canvas, center, size); Track(1, canvas, center, size); }
        Light(canvas, center, size, isDetailed);
    }
    public static void Orbit(SKCanvas canvas, SKPoint center, float size, double closing, bool isDetailed)
    {
        var unit = size / 2;
        using var shader = SKShader.CreateLinearGradient(new(center.X - unit * .8f, center.Y - unit * .8f), new(center.X + unit * .8f, center.Y + unit * .8f),
            isDetailed ? [Rgb(0x8491FF), Rgb(0x3E45A6), Rgb(0x36E0D0)] : [Rgb(0x8F9BFF), Rgb(0x5A63D8), Rgb(0x36E0D0)], SKShaderTileMode.Clamp);
        using var paint = Line((isDetailed ? .26f : .3f) * unit); paint.Shader = shader;
        Arc(canvas, center, .84f * unit, -20 - 15 * closing, 285 + 40 * closing, paint);
    }
    /// <summary>Feine Bahn, 0 außen und 1 innen.</summary>
    public static void Track(int index, SKCanvas canvas, SKPoint center, float size)
    {
        var unit = size / 2;
        using var paint = Line(Math.Max(.6f, .024f * unit)); paint.Color = Rgb(0xAFC0FF, .55);
        Arc(canvas, center, (index == 0 ? .58f : .42f) * unit, index == 0 ? 120 : -60, index == 0 ? 400 : 200, paint);
    }
    public static void Light(SKCanvas canvas, SKPoint center, float size, bool isDetailed, double strength = 1)
    {
        var unit = size / 2;
        Glow(canvas, center, .68f * unit, strength, Rgb(0xFFE3A6, .85), Rgb(0xFF9F5A, .34), Rgb(0xFF9F5A, 0));
        var core = (isDetailed ? .23f : .32f) * unit;
        using var shader = SKShader.CreateRadialGradient(center, core * 1.15f, [Rgb(0xFFFFFF), Rgb(0xFFF3DC), Rgb(0xFFDFA6)], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { IsAntialias = true, Shader = shader, Color = SKColors.White.WithAlpha((byte)(255 * strength)) };
        canvas.DrawCircle(center, core, paint);
    }
    public static void Glow(SKCanvas canvas, SKPoint center, float radius, double strength, params SKColor[] colors)
    {
        using var shader = SKShader.CreateRadialGradient(center, radius, colors, SKShaderTileMode.Clamp);
        using var paint = new SKPaint { IsAntialias = true, Shader = shader, Color = SKColors.White.WithAlpha((byte)Math.Clamp(255 * strength, 0, 255)) };
        canvas.DrawCircle(center, radius, paint);
    }
    public static SKPaint Line(float width) => new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round };
    /// <summary>Winkel in Grad, im Uhrzeigersinn ab rechts.</summary>
    public static void Arc(SKCanvas canvas, SKPoint center, float radius, double from, double to, SKPaint paint)
    {
        using var path = new SKPath();
        path.AddArc(new(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius), (float)from, (float)Math.Min(359.9, to - from));
        canvas.DrawPath(path, paint);
    }

    /// <summary>Das Programmsymbol: das Zeichen auf einer nachtblauen Kachel.</summary>
    public static SKBitmap Tile(int size)
    {
        var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear();
        float edge = size * .03f, round = size * .23f;
        using (var shader = SKShader.CreateLinearGradient(default, new(size, size), [Rgb(0x262B6E), Rgb(0x0A0B20)], SKShaderTileMode.Clamp))
        using (var paint = new SKPaint { IsAntialias = true, Shader = shader }) canvas.DrawRoundRect(new(edge, edge, size - edge, size - edge), round, round, paint);
        Mark(canvas, new(size / 2f, size / 2f), size * (size > 40 ? .66f : .74f), 0, size > 40);
        return bitmap;
    }
    /// <summary>Nur das Zeichen für den Infobereich. Auf heller und dunkler Taskleiste erkennbar.</summary>
    public static SKBitmap Glyph(int size)
    {
        var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear();
        Mark(canvas, new(size / 2f, size / 2f), size * .86f, 0, false);
        return bitmap;
    }
    public static byte[] Png(SKBitmap bitmap) { using (bitmap) { using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100); return data.ToArray(); } }

    /// <summary>Eine Symboldatei mit allen Größen, die Windows braucht.</summary>
    public static byte[] IconFile(Func<int, SKBitmap> draw, params int[] sizes)
    {
        var pictures = sizes.Select(size => Png(draw(size))).ToArray();
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream);
        writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
        var offset = 6 + 16 * sizes.Length;
        for (var index = 0; index < sizes.Length; index++)
        {
            writer.Write((byte)(sizes[index] & 0xFF)); writer.Write((byte)(sizes[index] & 0xFF)); writer.Write((short)0); writer.Write((short)1); writer.Write((short)32); writer.Write(pictures[index].Length); writer.Write(offset);
            offset += pictures[index].Length;
        }
        foreach (var picture in pictures) writer.Write(picture);
        writer.Flush();
        return stream.ToArray();
    }
}

/// <summary>Zeichnet mit Skia an Ort und Stelle, auf dem Grafikchip oder ohne.</summary>
internal sealed class SkiaPainting(Rect bounds, Action<SKCanvas, GRContext?> paint) : ICustomDrawOperation
{
    public Rect Bounds => bounds;
    public void Render(ImmediateDrawingContext context)
    {
        if (context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) is not ISkiaSharpApiLeaseFeature feature) return;
        using var lease = feature.Lease();
        lease.SkCanvas.Save();
        paint(lease.SkCanvas, lease.GrContext);
        lease.SkCanvas.Restore();
    }
    public bool HitTest(Point point) => false;
    public bool Equals(ICustomDrawOperation? other) => false;
    public void Dispose() { }
}

/// <summary>Ein Bild, das sich bewegen kann. Gezeichnet wird nur, solange es zu sehen ist und sich etwas ändert.</summary>
public abstract class Moving : Control
{
    protected double Time { get; private set; }
    private TimeSpan? last;
    private bool isRunning;
    protected abstract bool IsMoving { get; }
    protected abstract void Paint(SKCanvas canvas, float width, float height, double time);

    protected Moving() { IsHitTestVisible = false; }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Wake(); }
    protected void Wake()
    {
        InvalidateVisual();
        if (isRunning || Motion.IsStill || TopLevel.GetTopLevel(this) is not { } top) return;
        isRunning = true; last = null;
        top.RequestAnimationFrame(Frame);
    }
    private void Frame(TimeSpan now)
    {
        if (TopLevel.GetTopLevel(this) is not { } top || !IsMoving) { isRunning = false; return; }
        // 30 Bilder je Sekunde genügen für die ruhige Bewegung.
        if (last is not { } before || (now - before).TotalSeconds > .03) { Time += last is { } old ? Math.Min(.1, (now - old).TotalSeconds) : 0; last = now; InvalidateVisual(); }
        top.RequestAnimationFrame(Frame);
    }
    public sealed override void Render(DrawingContext context)
    {
        float width = (float)Bounds.Width, height = (float)Bounds.Height; var time = Time;
        if (width < 1) return;
        var reach = Bounds.Width;
        context.Custom(new SkiaPainting(new Rect(-reach, -reach, width + 2 * reach, height + 2 * reach), (canvas, _) => Paint(canvas, width, height, time)));
    }
}

public enum Mood { Awake, Searching, Content }

/// <summary>Der Lichtkern als lebendes Zeichen: ruht, kreist beim Suchen und schließt die Bahn, wenn etwas fertig ist.</summary>
public sealed class CoreMark : Moving
{
    private readonly Mood mood; private readonly bool isOnDisc;
    public CoreMark(Mood mood, double size, bool isOnDisc = true) { this.mood = mood; this.isOnDisc = isOnDisc; Width = size; Height = size; VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center; HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center; }
    protected override bool IsMoving => !Motion.IsReduced && (mood == Mood.Searching || mood == Mood.Content && Time < 1.1);
    protected override void Paint(SKCanvas canvas, float width, float height, double time)
    {
        SKPoint center = new(width / 2, height / 2); var size = isOnDisc ? width * .7f : width; var isDetailed = width > 40;
        if (isOnDisc)
        {
            using var shader = SKShader.CreateLinearGradient(default, new(width, height), [LightCore.Rgb(0x1E2256), LightCore.Rgb(0x0A0B20)], SKShaderTileMode.Clamp);
            using var fill = new SKPaint { IsAntialias = true, Shader = shader };
            canvas.DrawCircle(center, width / 2, fill);
            using var rim = LightCore.Line(1); rim.Color = LightCore.Rgb(0xAFC0FF, .22);
            canvas.DrawCircle(center, width / 2 - .5f, rim);
        }
        if (mood != Mood.Searching || Motion.IsReduced)
        {
            var closing = mood != Mood.Content ? 0 : Motion.IsReduced ? 1 : Motion.EaseOut(Math.Clamp((time - .1) / .9, 0, 1));
            LightCore.Mark(canvas, center, size, closing, isDetailed);
            return;
        }
        void Turned(double turns, Action draw) { canvas.Save(); canvas.RotateDegrees((float)(turns * 360 % 360), center.X, center.Y); draw(); canvas.Restore(); }
        if (isDetailed) LightCore.Orbit(canvas, center, size, 0, true); else Turned(time / 1.6, () => LightCore.Orbit(canvas, center, size, 0, false));
        if (isDetailed) { Turned(time / 5, () => LightCore.Track(0, canvas, center, size)); Turned(-time / 3.4, () => LightCore.Track(1, canvas, center, size)); }
        LightCore.Light(canvas, center, size, isDetailed, .86 + .14 * Math.Sin(time * Math.PI / 1.1));
    }
}

/// <summary>Lichtpunkte: nach innen beim Aufräumen, einmal nach außen beim Abschluss. Dazu zwei Ringe, wenn etwas geschafft ist.</summary>
public sealed class Sparks(bool isBurst, double core) : Moving
{
    private readonly (double Angle, double Start, double Speed, double Size, uint Color)[] points = Enumerable.Range(0, isBurst ? 54 : 44).Select(index => (
        Random.Shared.NextDouble() * 2 * Math.PI, Random.Shared.NextDouble() * (isBurst ? .22 : .9), .7 + Random.Shared.NextDouble() * .6, .7 + Random.Shared.NextDouble() * .7, new[] { 0x8F9BFFu, 0x36E0D0u, 0xFFD08Au }[index % 3])).ToArray();
    protected override bool IsMoving => !Motion.IsReduced && (!isBurst || Time < 1.4);
    protected override void Paint(SKCanvas canvas, float width, float height, double time)
    {
        if (Motion.IsReduced) return;
        SKPoint center = new(width / 2, height / 2); var reach = width / 2;
        foreach (var (angle, start, speed, size, color) in points)
        {
            var age = isBurst ? (time - start) / .9 : (time * speed + start) / .9 % 1;
            if (age is < 0 or > 1) continue;
            var away = isBurst ? reach * (.3 + .7 * age * speed) : reach * (1 - .75 * age);
            SKPoint at = new((float)(center.X + Math.Cos(angle) * away), (float)(center.Y + Math.Sin(angle) * away));
            LightCore.Glow(canvas, at, (float)(3.4 * size * (1 - .55 * age)), isBurst ? 1 - age : Math.Min(1, age * 6) * (1 - .4 * age), SKColors.White, LightCore.Rgb(color, .8), LightCore.Rgb(color, 0));
        }
        if (!isBurst) return;
        for (var ring = 0; ring < 2; ring++)
        {
            var age = time - ring * .16;
            if (age is < 0 or > 1) continue;
            var grown = Motion.EaseOut(age);
            using var shader = SKShader.CreateLinearGradient(default, new(width, height), [LightCore.Rgb(0x7F8CFF), LightCore.Rgb(0x36D6CC)], SKShaderTileMode.Clamp);
            using var paint = LightCore.Line((float)(5 - 4.5 * grown)); paint.Shader = shader; paint.Color = SKColors.White.WithAlpha((byte)(204 * (1 - grown)));
            canvas.DrawCircle(center, (float)(core / 2 * (.8 + 1.1 * grown)), paint);
        }
    }
}

/// <summary>Kleiner Wartekreis.</summary>
public sealed class Spinner : Moving
{
    protected override bool IsMoving => true;
    protected override void Paint(SKCanvas canvas, float width, float height, double time)
    {
        using var paint = LightCore.Line(width * .12f); paint.Color = LightCore.Rgb(0x7F8CFF);
        LightCore.Arc(canvas, new(width / 2, height / 2), width * .4f, time * 400 % 360, time * 400 % 360 + 250, paint);
    }
}
