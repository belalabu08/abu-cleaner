using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using SkiaSharp;

namespace AbuCleaner.App;

public enum Words { None, Beside, Below }
public enum LayerStyle { Plain, Sea, Beam }
/// <summary>Eine Schicht im Lichtspeicher. <paramref name="Share"/> ist ihr Anteil an der Höhe des Gefäßes.</summary>
public sealed record Layer(string Id, double Share, Color Color, LayerStyle Style, bool IsLit);
/// <summary>Ein Gefäß voller Licht. Das offene hat oben Luft und eine Sonne auf der Oberfläche.</summary>
/// <param name="Key">Wechselt der Inhalt ganz, wachsen die neuen Schichten aus <paramref name="Origin"/> heraus.</param>
public sealed record Vessel(bool IsOpen, Rect Frame, IReadOnlyList<Layer> Layers, bool IsRough, string Key, (double From, double To)? Origin)
{
    public bool Equals(Vessel? other) => other is not null && IsOpen == other.IsOpen && Frame == other.Frame && IsRough == other.IsRough && Key == other.Key && Origin == other.Origin && Layers.SequenceEqual(other.Layers);
    public override int GetHashCode() => HashCode.Combine(IsOpen, Frame, Key);
}
public sealed record Source(Point Center, double Radius, double Disc, double Energy, Words Words);

/// <summary>Was die Oberfläche dem Lichtraum mitteilt: wo die Nacht liegt, woher das Licht kommt und wie viel gerade passiert.</summary>
public sealed class LightState
{
    /// <summary>Gilt für alles, was im Lichtraum liegt. Blätter davor haben keinen.</summary>
    public static readonly AttachedProperty<LightState?> Property = AvaloniaProperty.RegisterAttached<Control, LightState?>("Light", typeof(LightState), null, true);
    public static readonly Stopwatch Clock = Stopwatch.StartNew();
    public static double Now => Clock.Elapsed.TotalSeconds;

    internal readonly List<(object Id, Rect Frame, double Since)> Pools = [];
    internal readonly List<(object Id, Source Source)> Sources = [];
    internal readonly List<(object Id, Vessel Vessel)> Vessels = [];
    internal (Point At, double Start)? Pulse;
    internal double? Flash;
    internal Action Changed = () => { };
    internal Visual? Root;
    public double Edge { get; set { if (field != value) { field = value; Changed(); } } } = 250;
    public double Sun { get; set { if (field != value) { field = value; Changed(); } } } = 120;

    public void Send(Point from) { Pulse = (from, Now); Changed(); }
    public void Celebrate() { Flash = Now; Changed(); }
    public void Pool(object id, Rect? frame)
    {
        var index = Pools.FindIndex(pool => pool.Id == id);
        if (frame is not { } at) { if (index >= 0) Pools.RemoveAt(index); }
        else if (index >= 0) Pools[index] = (id, at, Pools[index].Since); else Pools.Add((id, at, Now));
        Changed();
    }
    public void Put(object id, Source? source) { Sources.RemoveAll(item => item.Id == id); if (source is not null) Sources.Add((id, source)); Changed(); }
    public void Put(object id, Vessel? vessel)
    {
        var index = Vessels.FindIndex(item => item.Id == id);
        if (vessel is null) { if (index >= 0) Vessels.RemoveAt(index); }
        else if (index >= 0) { if (Vessels[index].Vessel == vessel) return; Vessels[index] = (id, vessel); } else Vessels.Add((id, vessel));
        Changed();
    }
}

/// <summary>Meldet dem Lichtraum, wo diese Stelle liegt. Bewegungen beim Einsteigen zählen nicht mit.</summary>
public abstract class Beacon : Decorator
{
    protected LightState? Light { get; private set; }
    private Rect last;
    private bool isHere;
    protected Beacon() => LayoutUpdated += (_, _) => Look();
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Light = GetValue(LightState.Property); isHere = true; last = default; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); isHere = false; if (Light is { } light) Gone(light); }
    private void Look()
    {
        if (!isHere || Light is not { Root: { } root } light || Bounds.Width <= 1 || Place(this, root) is not { } frame || frame == last) return;
        last = frame; Moved(light, frame);
    }
    protected void Again() { if (isHere && Light is { } light && last.Width > 1) Moved(light, last); }
    protected abstract void Moved(LightState light, Rect frame);
    protected abstract void Gone(LightState light);
    public static Rect? Place(Visual of, Visual root)
    {
        var at = default(Point);
        for (var next = of; next is not null; next = (Visual?)Avalonia.VisualTree.VisualExtensions.GetVisualParent(next)) { if (next == root) return new Rect(at, of.Bounds.Size); at += next.Bounds.Position; }
        return null;
    }
}

/// <summary>Bühne: ein Fenster in die Nacht, genau so groß wie ihr Inhalt. Darauf ist alles dunkel.
/// Nicht in Listen verwenden, die scrollen: Der klare Rand liefe dem Inhalt sonst hinterher.</summary>
public sealed class NightStage : Beacon
{
    public NightStage(Control child) => Child = Ui.Dark(new Border { ClipToBounds = true, CornerRadius = new(26), Child = child });
    protected override void Moved(LightState light, Rect frame) => light.Pool(this, frame);
    protected override void Gone(LightState light) => light.Pool(this, null);
}

/// <summary>Großer Lichtkern: saugt beim Arbeiten Licht ein, feiert das Ende und ist die Lichtquelle des Raums.</summary>
public sealed class Stage : Beacon
{
    private readonly Mood mood; private readonly double size; private readonly bool hasDisc; private readonly Words words;
    public Stage(Mood mood, double size = 130, bool hasDisc = true, Words words = Words.Below)
    {
        this.mood = mood; this.size = size; this.hasDisc = hasDisc; this.words = words;
        Width = size; Height = size; HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center; VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var inRoom = Light is not null; var panel = new Panel();
        if (mood != Mood.Awake) { var field = size * (mood == Mood.Searching ? 1.7 : 2); panel.Children.Add(new Sparks(mood == Mood.Content, size) { Width = field, Height = field, Margin = new((size - field) / 2) }); }
        panel.Children.Add(new CoreMark(mood, size * (hasDisc && inRoom ? .7 : 1), hasDisc && !inRoom));
        Child = panel;
        if (mood == Mood.Content) Light?.Celebrate();
    }
    protected override void Moved(LightState light, Rect frame) =>
        light.Put(this, new Source(frame.Center, frame.Width / 2, hasDisc ? frame.Width * .62 : 0, mood == Mood.Searching ? 1 : 0, words));
    protected override void Gone(LightState light) => light.Put(this, (Source?)null);
}

/// <summary>Ein Wert, der seinem Ziel weich folgt und dabei Schwung behält.</summary>
internal sealed class Spring(double value, double response, double damping = .86)
{
    public double Value = value, Target = value, Speed;
    public bool IsSettled => Math.Abs(Value - Target) < .004 * Math.Max(1, Math.Abs(Target)) && Math.Abs(Speed) < .02 * Math.Max(1, Math.Abs(Target));
    public void Snap() { Value = Target; Speed = 0; }
    public void Step(double time)
    {
        double omega = 2 * Math.PI / response; var slices = Math.Max(1, (int)Math.Ceiling(time / .008)); var dt = time / slices;
        for (var index = 0; index < slices; index++) { Speed += (omega * omega * (Target - Value) - 2 * damping * omega * Speed) * dt; Value += Speed * dt; }
    }
}

/// <summary>Füllstand eines Gefäßes: Jede Schicht folgt ihrer Dicke mit Schwung, dabei schwappt das Licht.</summary>
internal sealed class Tide
{
    public const int Most = 14;
    private sealed record Flow(Layer Layer, Spring Share, Spring Lit);
    public Rect Frame = new(0, 0, 2, 2);
    public readonly Spring On = new(0, .4, 1), Offset = new(0, .55, .9), Rough = new(0, .8, 1);
    private List<Flow> layers = [];
    private object? owner; private string key = "";
    public int Count => layers.Count;
    public int Beam => layers.FindIndex(flow => flow.Layer.Style == LayerStyle.Beam);

    public void Aim(object? id, Vessel? vessel)
    {
        if (vessel is null) { On.Target = 0; return; }
        bool isNew = id != owner || On.Value < .02, isTurned = !isNew && vessel.Key != key;
        if (isNew) layers = [];
        var old = layers.GroupBy(flow => flow.Layer.Id).ToDictionary(group => group.Key, group => group.First()); var start = isTurned ? vessel.Origin : null;
        layers = vessel.Layers.Take(Most).Select(layer =>
        {
            var before = old.GetValueOrDefault(layer.Id);
            var share = start is { } from ? new Spring(layer.Share * (from.To - from.From), .55, .9) : before?.Share ?? new Spring(0, vessel.IsOpen ? .85 : .6, vessel.IsOpen ? .7 : .9);
            var lit = before?.Lit ?? new Spring(1, .22, 1);
            share.Target = layer.Share; lit.Target = layer.IsLit ? 1 : 0;
            return new Flow(layer, share, lit);
        }).ToList();
        if (start is { } origin) { Offset.Value = origin.From; Offset.Speed = 0; } else if (isNew) Offset.Snap();
        Frame = vessel.Frame; owner = id; key = vessel.Key; On.Target = 1; Rough.Target = vessel.IsRough ? 1 : 0;
    }
    private IEnumerable<Spring> All => layers.SelectMany(flow => new[] { flow.Share, flow.Lit }).Append(On).Append(Offset).Append(Rough);
    public void Snap() { foreach (var spring in All) spring.Snap(); }
    public void Step(double time) { foreach (var spring in All) spring.Step(time); }
    public bool IsSettled => All.All(spring => spring.IsSettled);
    /// <summary>Schwappt, solange sich der Pegel bewegt.</summary>
    public double Unrest => Math.Min(1, Math.Max(0, Rough.Value) + Math.Min(.6, Math.Abs(layers.Sum(flow => flow.Share.Speed)) * .35));

    /// <summary>Oberkante, Unterkante, Helligkeit, Art und Farbe je Schicht. Offene Gefäße füllen sich vom Boden aus.</summary>
    public float[] Spans(bool isOpen)
    {
        var data = new float[Most * 8];
        var edge = isOpen ? 1 - Math.Min(1, layers.Sum(flow => Math.Max(0, flow.Share.Value))) : Offset.Value;
        for (var index = 0; index < layers.Count; index++)
        {
            var (layer, share, lit) = layers[index]; var next = edge + Math.Max(0, share.Value); var tone = VesselColors.Deepened(layer.Color);
            float[] part = [(float)edge, (float)next, (float)Math.Clamp(lit.Value, 0, 1), (float)layer.Style, tone.R, tone.G, tone.B, 1];
            part.CopyTo(data, index * 8);
            edge = next;
        }
        return data;
    }
}

internal static class VesselColors
{
    /// <summary>Weiß oder Nachtblau, je nachdem, was auf dieser Farbe besser lesbar ist.</summary>
    public static bool IsDeep(Color color)
    {
        static double Linear(double value) => value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        var light = .2126 * Linear(color.R / 255.0 * .93) + .7152 * Linear(color.G / 255.0 * .93) + .0722 * Linear(color.B / 255.0 * .93);
        return 1.05 / (light + .05) >= (light + .05) / .053;
    }
    /// <summary>Farbe im Gefäß: unter weißer Schrift eine Spur tiefer, unter dunkler eine Spur heller als in der Liste.</summary>
    public static (float R, float G, float B) Deepened(Color color) { var by = IsDeep(color) ? .93f : 1.05f; return (color.R / 255f * by, color.G / 255f * by, color.B / 255f * by); }
}

/// <summary>Alle Werte für ein Bild. Wird auf dem Zeichen-Thread gelesen und danach verworfen.</summary>
internal sealed record Frame(float Width, float Height, float Scale, float[] Room, float[] Shore, float[] Pointer, float[] Pulse, float[] Core, float[] Extra, float[] Words, float[] Stage,
    float[] Boxes, float[] Forms, float[] Beam, float[] Whole, float[] Folder);

/// <summary>Der Lichtraum als Fläche. Liegt einmal hinter dem ganzen Fenster.</summary>
public sealed class LightField : Control
{
    /// <summary>Nur für Prüfläufe: rechnet das volle Bild auch ohne Grafikchip.</summary>
    public static bool Insists;
    /// <summary>Kein Grafikchip nutzbar, etwa über Fernzugriff. Dann zeichnet eine einfache, ruhende Fassung.</summary>
    internal static volatile bool IsPlain;

    private readonly LightState state;
    private double last, slow, time = Motion.IsStill ? 40 : Random.Shared.NextDouble() * 400, quality = 1.5;
    private readonly Spring dark, edge, sun, stageX = new(0, .5), stageY = new(0, .5), stageWidth = new(1, .5), stageHeight = new(1, .5), stageOn = new(0, .3, 1), energy = new(0, .9, 1),
        coreX = new(0, .6), coreY = new(0, .6), coreRadius = new(1, .6), coreOn = new(0, .5, 1), disc = new(0, .55, .72), beside = new(0, .6, 1), below = new(0, .6, 1), pointerX = new(0, .5), pointerY = new(0, .5), pointerOn = new(0, .6, 1);
    private readonly Spring[] springs;
    private readonly Tide whole = new(), folder = new();
    private object? stageOwner;
    private bool isFirst = true, isRunning;
    public bool IsActive { get; set { field = value; if (value) Wake(); } } = true;

    public LightField(LightState state)
    {
        this.state = state; IsHitTestVisible = false;
        dark = new(0, .8, 1); edge = new(state.Edge, .7); sun = new(state.Sun, .5, .78);
        springs = [dark, edge, sun, stageX, stageY, stageWidth, stageHeight, stageOn, energy, coreX, coreY, coreRadius, coreOn, disc, beside, below];
        state.Changed = Wake;
        ActualThemeVariantChanged += (_, _) => Wake();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.AddHandler(PointerMovedEvent, (_, args) =>
            {
                var at = args.GetPosition(this);
                pointerX.Target = at.X; pointerY.Target = at.Y;
                if (pointerOn.Target == 0) { pointerX.Snap(); pointerY.Snap(); }
                pointerOn.Target = 1;
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
            top.PointerExited += (_, _) => pointerOn.Target = 0;
        }
        Wake();
    }

    private void Wake()
    {
        if (Motion.IsStill || isFirst || Motion.IsReduced) { Aim(); Settle(); InvalidateVisual(); }
        if (Motion.IsStill || isRunning || TopLevel.GetTopLevel(this) is not { } top) return;
        isRunning = true; last = 0;
        top.RequestAnimationFrame(Tick);
    }

    private void Tick(TimeSpan at)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) { isRunning = false; return; }
        var now = LightState.Now;
        var isMoving = !(springs.All(spring => spring.IsSettled) && whole.IsSettled && folder.IsSettled) || state.Pulse is { } pulse && now - pulse.Start < 2 || state.Flash is { } flash && now - flash < 2.5;
        var isAlive = IsActive && !Motion.IsReduced && !IsPlain;
        // Ruhiges Wogen braucht nur 30 Bilder je Sekunde, Übergänge bekommen alle.
        if (last > 0 && !isMoving && now - last < .03) { top.RequestAnimationFrame(Tick); return; }
        var passed = last == 0 ? 0 : Math.Min(.1, now - last);
        // Kommt der Grafikchip dauerhaft nicht hinterher, wird das weiche Licht etwas gröber gerechnet.
        if (last > 0 && isAlive) slow = passed > .05 ? slow + 1 : Math.Max(0, slow - .5);
        if (slow > 24 && quality > .5) { quality -= .35; slow = 0; }
        last = now; isFirst = false;
        Aim(); Advance(passed);
        InvalidateVisual();
        if (isAlive || isMoving && !Motion.IsReduced) top.RequestAnimationFrame(Tick); else isRunning = false;
    }

    private void Aim()
    {
        dark.Target = ActualThemeVariant == ThemeVariant.Dark ? 1 : 0; edge.Target = state.Edge; sun.Target = state.Sun;
        if (state.Pools.Count > 0)
        {
            var (id, frame, since) = state.Pools[^1];
            stageOn.Target = 1;
            stageX.Target = frame.Center.X; stageY.Target = frame.Center.Y; stageWidth.Target = frame.Width / 2; stageHeight.Target = frame.Height / 2;
            // Bei Größenänderungen muss die Bühne am Inhalt kleben, nur beim Wechsel fließt sie von einem Ort zum nächsten.
            if (stageOn.Value < .05 || id == stageOwner && LightState.Now - since > 1) SnapStage();
            stageOwner = id;
        }
        else { stageOn.Target = 0; stageOwner = null; }
        var source = state.Sources.Count > 0 ? state.Sources[^1].Source : null;
        if (source is not null)
        {
            coreX.Target = source.Center.X; coreY.Target = source.Center.Y; coreRadius.Target = source.Radius;
            if (coreOn.Value < .05) { coreX.Snap(); coreY.Snap(); coreRadius.Snap(); }
            beside.Target = source.Words == Words.Beside ? 1 : 0; below.Target = source.Words == Words.Below ? 1 : 0;
        }
        coreOn.Target = source is null ? 0 : 1; disc.Target = source?.Disc ?? 0; energy.Target = source?.Energy ?? 0;
        var open = state.Vessels.FindLast(item => item.Vessel.IsOpen); var closed = state.Vessels.FindLast(item => !item.Vessel.IsOpen);
        whole.Aim(open.Id, open.Vessel); folder.Aim(closed.Id, closed.Vessel);
    }
    private void SnapStage() { stageX.Snap(); stageY.Snap(); stageWidth.Snap(); stageHeight.Snap(); }
    private void Settle() { foreach (var spring in springs) spring.Snap(); whole.Snap(); folder.Snap(); }
    private void Advance(double passed)
    {
        if (!Motion.IsReduced) time += passed * (1 + 1.6 * energy.Value);
        if (passed <= 0) return;
        foreach (var spring in springs) spring.Step(passed);
        whole.Step(passed); folder.Step(passed); pointerX.Step(passed); pointerY.Step(passed); pointerOn.Step(passed);
    }

    private Frame Snapshot(float scale)
    {
        static float[] Four(double a, double b, double c, double d) => [(float)a, (float)b, (float)c, (float)d];
        static float[] Box(Tide tide) => Four(tide.Frame.Center.X, tide.Frame.Center.Y, tide.Frame.Width / 2, tide.Frame.Height / 2);
        static float[] Form(Tide tide, bool isOpen) => Four(Math.Clamp(tide.On.Value, 0, 1), isOpen ? 1 : 0, tide.Count, tide.Unrest);
        var now = LightState.Now; var still = Motion.IsReduced;
        var pulse = !still && state.Pulse is { } sent && now - sent.Start < 2.5 ? sent : ((Point At, double Start)?)null; double? flash = !still && state.Flash is { } lit && now - lit < 2.5 ? now - lit : null;
        float[] sea = whole.Spans(true), slices = folder.Spans(false); var beam = whole.Beam;
        double top = whole.Frame.Y, height = whole.Frame.Height;
        return new((float)Bounds.Width, (float)Bounds.Height, scale,
            Four(Bounds.Width, Bounds.Height, time % 3600, Math.Clamp(dark.Value, 0, 1)), Four(edge.Value, Math.Clamp(stageOn.Value, 0, 1), sun.Value, Math.Max(0, energy.Value)),
            Four(pointerX.Value, pointerY.Value, Math.Max(0, pointerOn.Value), scale), Four(pulse?.At.X ?? 0, pulse?.At.Y ?? 0, pulse is { } wave ? now - wave.Start : 9, pulse is null ? 0 : 1),
            Four(coreX.Value, coreY.Value, coreRadius.Value, Math.Clamp(coreOn.Value, 0, 1)), Four(Math.Max(0, disc.Value), flash is null ? 0 : 1, flash ?? 9, 0), Four(beside.Value, below.Value, 0, 0),
            Four(stageX.Value, stageY.Value, Math.Max(27, stageWidth.Value), Math.Max(27, stageHeight.Value)), [.. Box(whole), .. Box(folder)], [.. Form(whole, true), .. Form(folder, false)],
            beam < 0 ? new float[4] : Four(top + sea[beam * 8] * height, top + sea[beam * 8 + 1] * height, Math.Min(whole.On.Value, folder.On.Value), 0), sea, slices);
    }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width < 2 || Bounds.Height < 2) return;
        var density = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        // Weiches Licht braucht keine volle Auflösung, die feinen Bahnen etwas mehr als einfache.
        var frame = Snapshot((float)Math.Min(quality, density));
        context.Custom(new SkiaPainting(new Rect(Bounds.Size), (canvas, chip) => LightPainter.Draw(canvas, chip, frame, (float)density)));
    }
}

/// <summary>Bringt ein Bild auf die Leinwand: mit Grafikchip als Lichtraum, sonst als ruhige Flächen mit derselben Aufteilung.</summary>
internal static class LightPainter
{
    public static void Draw(SKCanvas canvas, GRContext? chip, Frame frame, float density)
    {
        LightField.IsPlain = chip is null && !LightField.Insists || LightShader.Room is null || LightShader.Vessel is null;
        if (LightField.IsPlain) { PlainRoom.Draw(canvas, frame); return; }
        if (Math.Abs(frame.Scale - density) < .01) { Paint(canvas, frame); return; }
        var info = new SKImageInfo((int)Math.Ceiling(frame.Width * frame.Scale), (int)Math.Ceiling(frame.Height * frame.Scale));
        using var surface = chip is null ? SKSurface.Create(info) : SKSurface.Create(chip, true, info);
        if (surface is null) { Paint(canvas, frame); return; }
        surface.Canvas.Scale(frame.Scale);
        Paint(surface.Canvas, frame);
        using var picture = surface.Snapshot(); using var plain = new SKPaint();
        canvas.DrawImage(picture, new SKRect(0, 0, info.Width, info.Height), new SKRect(0, 0, info.Width / frame.Scale, info.Height / frame.Scale), new SKSamplingOptions(SKFilterMode.Linear), plain);
    }

    private static void Paint(SKCanvas canvas, Frame frame)
    {
        using (var values = new SKRuntimeEffectUniforms(LightShader.Room!))
        {
            values["room"] = frame.Room; values["shore"] = frame.Shore; values["pointer"] = frame.Pointer; values["pulse"] = frame.Pulse; values["core"] = frame.Core; values["extra"] = frame.Extra;
            values["words"] = frame.Words; values["stage"] = frame.Stage; values["box"] = frame.Boxes; values["form"] = frame.Forms; values["beam"] = frame.Beam;
            using var shader = LightShader.Room!.ToShader(values); using var paint = new SKPaint { Shader = shader };
            canvas.DrawRect(0, 0, frame.Width, frame.Height, paint);
        }
        for (var index = 0; index < 2; index++)
        {
            var box = frame.Boxes.AsSpan(index * 4, 4).ToArray(); var form = frame.Forms.AsSpan(index * 4, 4).ToArray();
            if (form[0] < .01 || box[2] < 2) continue;
            using var values = new SKRuntimeEffectUniforms(LightShader.Vessel!);
            values["box"] = box; values["form"] = form; values["more"] = new[] { frame.Room[2], frame.Pointer[2], frame.Pointer[0], frame.Pointer[1] }; values["layer"] = index == 0 ? frame.Whole : frame.Folder;
            using var shader = LightShader.Vessel!.ToShader(values); using var paint = new SKPaint { Shader = shader };
            canvas.DrawRect(box[0] - box[2] - 1, box[1] - box[3] - 1, 2 * box[2] + 2, 2 * box[3] + 2, paint);
        }
    }
}

/// <summary>Dieselbe Aufteilung ohne Bewegung und ohne Grafikchip.</summary>
internal static class PlainRoom
{
    public static void Draw(SKCanvas canvas, Frame frame)
    {
        float width = frame.Width, height = frame.Height, reach = Math.Max(width, height), edge = frame.Shore[0], shown = frame.Shore[1]; var isDark = frame.Room[3] > .5;
        canvas.Save(); canvas.ClipRect(new(0, 0, width, height));
        using (var ground = new SKPaint { Color = LightCore.Rgb(isDark ? 0x0B0C1Du : 0xF3F4FBu) }) canvas.DrawRect(0, 0, width, height, ground);
        void Veil(uint color, double strength, float x, float y, float size) => LightCore.Glow(canvas, new(x, y), size, 1, LightCore.Rgb(color, strength), LightCore.Rgb(color, 0));
        Veil(isDark ? 0x4C54F0u : 0xB4BBFFu, isDark ? .32 : .5, edge, 0, reach * .8f); Veil(isDark ? 0x0FA59Eu : 0xA4ECE6u, isDark ? .26 : .4, width, height, reach * .7f); Veil(isDark ? 0x8A35D8u : 0xFFD2B8u, isDark ? .24 : .38, width, 0, reach * .55f);

        // Seitenleiste, rechts weich auslaufend
        using (var night = SKShader.CreateLinearGradient(default, new(edge, height), [LightCore.Rgb(0x22265E), LightCore.Rgb(0x0B0C26)], SKShaderTileMode.Clamp))
        using (var fade = SKShader.CreateLinearGradient(new(edge - 26, 0), new(edge + 34, 0), [SKColors.Black, SKColors.Transparent], SKShaderTileMode.Clamp))
        using (var both = SKShader.CreateCompose(fade, night, SKBlendMode.SrcIn)) using (var paint = new SKPaint { Shader = both }) canvas.DrawRect(0, 0, edge + 34, height, paint);
        LightCore.Glow(canvas, new(edge, frame.Shore[2]), 130, .55, LightCore.Rgb(0xFFC9A0, .9), LightCore.Rgb(0xE8577E, .3), LightCore.Rgb(0xE8577E, 0));

        if (shown > .01)
        {
            float x = frame.Stage[0], y = frame.Stage[1], w = frame.Stage[2], h = frame.Stage[3];
            using var pane = new SKRoundRect(new(x - w, y - h, x + w, y + h), 26);
            using (var night = SKShader.CreateLinearGradient(new(x - w, y - h), new(x + w, y + h), [LightCore.Rgb(0x272C78), LightCore.Rgb(0x0D0F2C)], SKShaderTileMode.Clamp))
            using (var paint = new SKPaint { IsAntialias = true, Shader = night, Color = SKColors.White.WithAlpha((byte)(255 * shown)) }) canvas.DrawRoundRect(pane, paint);
            canvas.Save(); canvas.ClipRoundRect(pane, SKClipOperation.Intersect, true);
            Core(canvas, frame);
            Vessels(canvas, frame);
            canvas.Restore();
            using var rim = LightCore.Line(1); rim.Color = LightCore.Rgb(0xAEB8FF, .3 * shown);
            canvas.DrawRoundRect(pane, rim);
        }
        else Core(canvas, frame);
        canvas.Restore();
    }
    private static void Core(SKCanvas canvas, Frame frame)
    {
        if (frame.Core[3] < .01) return;
        SKPoint at = new(frame.Core[0], frame.Core[1]);
        if (frame.Extra[0] > 1)
        {
            using var night = SKShader.CreateLinearGradient(new(at.X, at.Y - frame.Extra[0]), new(at.X, at.Y + frame.Extra[0]), [LightCore.Rgb(0x262B6E), LightCore.Rgb(0x0D0F2C)], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { IsAntialias = true, Shader = night };
            canvas.DrawCircle(at, frame.Extra[0], paint);
        }
        LightCore.Glow(canvas, at, frame.Core[2] * (frame.Extra[0] > 1 ? 1.15f : 2.6f), .7 * frame.Core[3], LightCore.Rgb(0xFFB56B, .55), LightCore.Rgb(0x7A6BFF, .35), LightCore.Rgb(0x7A6BFF, 0));
    }
    private static void Vessels(SKCanvas canvas, Frame frame)
    {
        for (var index = 0; index < 2; index++)
        {
            if (frame.Forms[index * 4] < .01) continue;
            float x = frame.Boxes[index * 4], y = frame.Boxes[index * 4 + 1], w = frame.Boxes[index * 4 + 2], h = frame.Boxes[index * 4 + 3], top = y - h; var data = index == 0 ? frame.Whole : frame.Folder;
            using var glass = new SKRoundRect(new(x - w, y - h, x + w, y + h), Math.Min(16, Math.Min(w, h)));
            canvas.Save(); canvas.ClipRoundRect(glass, SKClipOperation.Intersect, true);
            using (var sky = new SKPaint { Color = LightCore.Rgb(0x14173F) }) canvas.DrawRect(x - w, top, 2 * w, 2 * h, sky);
            for (var layer = 0; layer < (int)frame.Forms[index * 4 + 2]; layer++)
            {
                float from = top + data[layer * 8] * 2 * h, to = top + data[layer * 8 + 1] * 2 * h; if (to - from < .1) continue;
                SKColor Shade(float by) => data[layer * 8 + 3] switch { > 1.5f => by > 1 ? LightCore.Rgb(0xFFD79E) : LightCore.Rgb(0xF0956A), > .5f => by > 1 ? LightCore.Rgb(0x6F7CF6) : LightCore.Rgb(0x27AFB4), _ => new((byte)Math.Min(255, data[layer * 8 + 4] * 255 * by), (byte)Math.Min(255, data[layer * 8 + 5] * 255 * by), (byte)Math.Min(255, data[layer * 8 + 6] * 255 * by)) };
                using var fill = SKShader.CreateLinearGradient(new(0, from), new(0, to), [Shade(1.06f), Shade(.88f)], SKShaderTileMode.Clamp);
                using var paint = new SKPaint { Shader = fill, Color = SKColors.White.WithAlpha((byte)(255 * (.45 + .55 * data[layer * 8 + 2]))) };
                canvas.DrawRect(x - w, from, 2 * w, Math.Max(.5f, to - from - 1), paint);
            }
            canvas.Restore();
            using var rim = LightCore.Line(1.2f); rim.Color = LightCore.Rgb(0xC9D2FF, .5);
            canvas.DrawRoundRect(glass, rim);
        }
        if (frame.Beam[2] < .01) return;
        float left = frame.Boxes[0] + frame.Boxes[2], right = frame.Boxes[4] - frame.Boxes[6];
        using var cone = new SKPath();
        cone.MoveTo(left, frame.Beam[0]); cone.LineTo(right, frame.Boxes[5] - frame.Boxes[7] + 10); cone.LineTo(right, frame.Boxes[5] + frame.Boxes[7] - 10); cone.LineTo(left, frame.Beam[1]); cone.Close();
        using var light = SKShader.CreateLinearGradient(new(left, 0), new(right, 0), [LightCore.Rgb(0xFFC98A, .5), LightCore.Rgb(0xFFC98A, .08)], SKShaderTileMode.Clamp);
        using var ray = new SKPaint { IsAntialias = true, Shader = light };
        canvas.DrawPath(cone, ray);
    }
}
