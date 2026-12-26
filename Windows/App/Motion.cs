using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;

namespace AbuCleaner.App;

/// <summary>Zeit und Form aller Bewegungen. Sind Animationen in Windows ausgeschaltet, bleibt nur ein kurzes Überblenden.</summary>
public static partial class Motion
{
    /// <summary>Nur für Prüfläufe: Alles steht sofort an seinem Platz.</summary>
    public static bool IsStill;
    public static bool IsReduced { get; private set; } = Reduced();
    public static void Refresh() => IsReduced = Reduced();
    /// <summary>Wird gerade etwas Neues aufgebaut? Nur dann steigen Teile ein.</summary>
    internal static bool Arriving = true;

    private static bool Reduced()
    {
        if (IsStill || !OperatingSystem.IsWindows()) return IsStill;
        var on = 1;
        return SystemParametersInfo(0x1042, 0, ref on, 0) && on == 0;   // SPI_GETCLIENTAREAANIMATION
    }
    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SystemParametersInfo(uint action, uint value, ref int data, uint flags);

    public static double EaseOut(double x) => 1 - Math.Pow(1 - x, 3);
    /// <summary>Feder mit leichtem Nachschwingen.</summary>
    public static double Springy(double x) => x >= 1 ? 1 : 1 - Math.Exp(-6.2 * x) * (Math.Cos(5.2 * x) + 6.2 / 5.2 * Math.Sin(5.2 * x) * .82);

    /// <summary>Läuft einmal von 0 bis 1. Ohne Fenster springt es ans Ende.</summary>
    public static void Run(Visual on, double seconds, Action<double> step, Func<double, double>? ease = null, double delay = 0, Action? done = null)
    {
        if (IsStill || TopLevel.GetTopLevel(on) is not { } top) { step(1); done?.Invoke(); return; }
        TimeSpan? start = null;
        void Frame(TimeSpan now)
        {
            start ??= now;
            var passed = (now - start.Value).TotalSeconds - delay;
            if (passed >= seconds || TopLevel.GetTopLevel(on) is null) { step(1); done?.Invoke(); return; }
            if (passed > 0) step((ease ?? EaseOut)(passed / seconds));
            top.RequestAnimationFrame(Frame);
        }
        top.RequestAnimationFrame(Frame);
    }

    /// <summary>Neue Inhalte steigen ein kleines Stück auf oder kommen von der Seite.</summary>
    public static void Enter(Control control, Point from, int index = 0)
    {
        if (IsStill) return;
        var shift = IsReduced ? null : new TranslateTransform(from.X, from.Y);
        control.Opacity = 0; control.RenderTransform = shift;
        void Go() => Run(control, IsReduced ? .1 : .42, x =>
        {
            control.Opacity = Math.Clamp(x * 1.25, 0, 1);
            if (shift is not null) { shift.X = from.X * (1 - x); shift.Y = from.Y * (1 - x); }
        }, Springy, Math.Min(index, 8) * .04, () => { control.Opacity = 1; control.RenderTransform = null; });
        if (TopLevel.GetTopLevel(control) is not null) Go();
        else
        {
            void Once(object? sender, VisualTreeAttachmentEventArgs e) { control.AttachedToVisualTree -= Once; Go(); }
            control.AttachedToVisualTree += Once;
        }
    }

    /// <summary>Teile eines Bereichs steigen kurz nacheinander ein. Bedienbar sind sie sofort.</summary>
    public static T Arrives<T>(this T control, int index = 0) where T : Control { if (Arriving) Enter(control, new(0, 18), index); return control; }

    /// <summary>Weicher Wechsel für Farben, Deckkraft und Größe.</summary>
    public static T Soft<T>(this T control, params AvaloniaProperty[] properties) where T : Control
    {
        if (IsStill) return control;
        control.Transitions ??= [];
        foreach (var property in properties)
            control.Transitions.Add(property.PropertyType == typeof(double) ? new DoubleTransition { Property = property, Duration = TimeSpan.FromSeconds(.18), Easing = new CubicEaseOut() }
                : property.PropertyType == typeof(ITransform) ? new TransformOperationsTransition { Property = property, Duration = TimeSpan.FromSeconds(IsReduced ? 0 : .22), Easing = new CubicEaseOut() }
                : new BrushTransition { Property = property, Duration = TimeSpan.FromSeconds(.18) });
        return control;
    }
}
