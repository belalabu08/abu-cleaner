using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Transformation;

namespace AbuCleaner.App;

/// <summary>Ein Halt des Rundgangs. Titel und Symbol kommen vom Bereich selbst, damit beides nie auseinanderläuft.</summary>
public sealed record TourStop(Page Page, string Text, (string Symbol, string Text)[] Facts)
{
    public static TourStop[] All =>
    [
        new(Page.Guide, L("Clears out what your PC doesn’t need", "Räumt weg, was dein PC nicht braucht"), [("stars", L("Quick or deep", "Schnell oder gründlich")), ("eye", L("Review first, then confirm", "Erst ansehen, dann bestätigen")), ("undo", L("Restore from History", "Zurückholen über den Verlauf"))]),
        new(Page.Storage, L("What takes up how much space", "Was wie viel Platz braucht"), [("moon", L("Free on top, used below", "Oben frei, unten belegt")), ("layers", L("Every layer is a folder", "Jede Schicht ist ein Ordner")), ("pointer", L("Click one to open it", "Ein Klick öffnet ihn"))]),
        new(Page.Duplicates, L("One copy always stays", "Eine Fassung bleibt immer"), [("copies", L("Finds identical files", "Findet gleiche Dateien")), ("photo", L("Compares similar photos", "Vergleicht ähnliche Fotos")), ("choose", L("You choose what goes", "Du wählst, was wegkommt"))]),
        new(Page.Apps, L("Remove apps, leftovers included", "Samt Resten entfernen"), [("trash", L("Finds the leftovers too", "Findet auch die Reste")), ("clock", L("Shows what you haven’t used in ages", "Zeigt lange Unbenutztes")), ("power", L("Stops apps from starting on their own", "Hält den Autostart an"))]),
        new(Page.Care, L("Quick fixes when something’s stuck", "Kleine Hilfen, wenn etwas hakt"), [("trash", L("Empties the Recycle Bin", "Leert den Papierkorb")), ("wrench", L("Fixes small problems", "Löst kleine Probleme")), ("list", L("Step-by-step guides", "Anleitungen in Schritten"))]),
    ];
    /// <summary>Begrüßung, Rundgang, Wünsche. Gespeichert wird nur die Nummer, damit es nach einem Neustart weitergeht.</summary>
    public static int Last => All.Length + 1;
    public static TourStop? At(int step) => step >= 1 && step <= All.Length ? All[step - 1] : null;
}

/// <summary>Rahmen der Einführung beim ersten Start: Begrüßung, danach der Rundgang, dann drei Wünsche.</summary>
public static class Intro
{
    public const double Night = 380;
    private static AppModel Model => AppModel.Shared;
    private static void Go(int step) => Model.Settings.IntroStep.Value = step;

    private static void Finish(bool analyzes)
    {
        Model.Settings.IntroDone.Value = true; Go(0); Model.Open(Page.Overview);
        if (analyzes) Model.Analyze();
    }

    public static Control Make() => new Live(() =>
    {
        var isLast = Model.Settings.IntroStep.Value > 0;
        return Ui.H(0,
            Ui.Dark(Ui.V(34, new Stage(isLast ? Mood.Content : Mood.Awake, 200, false, Words.None).Pad(0, 0, 0, 30), Ui.Display("Abu Cleaner", 26, Tone.White).Centered()).Middle()).Size(Night - 20),
            Ui.V(0, Centered(isLast ? Wishes() : Welcome()).Pad(0, 40, 0, 0).Fill(),
                Ui.H(10, Progress(isLast ? TourStop.Last : 0), Ui.Spacer(), isLast ? Buttons.Side(L("Back", "Zurück"), () => Go(TourStop.All.Length)) : null,
                    isLast ? Buttons.Side(L("Just open", "Nur öffnen"), () => Finish(false)) : Buttons.Side(L("Skip", "Überspringen"), () => Go(TourStop.Last)),
                    isLast ? Buttons.Main(L("Scan PC", "PC untersuchen"), () => Finish(true)).Enter() : Buttons.Main(L("Start the tour", "Rundgang starten"), () => Go(1)).Enter()).Pad(0, 24)).Pad(84, 0, 48, 0).Fill()).Stretch();
    }, () => Model.Settings.IntroStep.Value > 0, new(0, 14));

    private static Control Centered(Control child) { var frame = new Border { Child = child.Middle(), MinHeight = 380 }; var view = Ui.Scroll(frame); frame.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch; return view; }
    private static Control Welcome() => Ui.V(26, Ui.Text(L("More space on your PC", "Mehr Platz auf deinem PC"), 25, weight: FontWeight.SemiBold, wraps: true).Arrives(),
        Ui.V(18, Promise(1, "eye", L("Nothing happens without your OK", "Du bestätigst alles")), Promise(2, "undo", L("Restore from the Recycle Bin", "Zurückholen aus dem Papierkorb")), Promise(3, "lock", L("Your data stays on your PC", "Deine Daten bleiben auf dem PC"))));
    private static Control Promise(int index, string symbol, string title) => Ui.H(16, Ui.Disc(symbol, 44, 21), Ui.Bold(title, 15)).Left().Arrives(index);
    private static Control Wishes() => Ui.V(20, Ui.Display(L("Almost done", "Fast fertig"), 25).Left().Arrives(), Sheets.Preferences().Arrives(1));

    /// <summary>Wo man in der Einführung steht.</summary>
    internal static Control Progress(int step)
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        for (var index = 0; index <= TourStop.Last; index++)
        {
            var mark = new Border { Width = index == step ? 28 : 10, Height = 6, CornerRadius = new(3) };
            if (index <= step) mark.Background = Tone.Orbit; else mark.Tint(Border.BackgroundProperty, Tone.Line);
            row.Children.Add(mark);
        }
        return row.Says(L($"Step {step + 1} of {TourStop.Last + 1}", $"Schritt {step + 1} von {TourStop.Last + 1}"));
    }
}

/// <summary>Rundgang durch die echte App: Das Licht in der Seitenleiste wandert von Bereich zu Bereich, rechts steht, was er kann.
/// Wer in der Leiste klickt, springt zu diesem Halt.</summary>
public sealed class Tour : Decorator
{
    private readonly AppModel model = AppModel.Shared;
    public Tour() => Child = Ui.H(0, new Sidebar(), new Live(() => TourStop.At(model.Settings.IntroStep.Value) is { } stop ? Halt(stop, model.Settings.IntroStep.Value) : null, () => model.Settings.IntroStep.Value, new(-26, 0)).Fill()).Stretch();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); model.Settings.IntroStep.Changed += Follow; model.Page.Changed += Turned; Follow(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); model.Settings.IntroStep.Changed -= Follow; model.Page.Changed -= Turned; }
    private void Follow() { if (TourStop.At(model.Settings.IntroStep.Peek) is { } stop) model.Page.Value = stop.Page; }
    private void Turned()
    {
        var index = Array.FindIndex(TourStop.All, stop => stop.Page == model.Page.Peek.Home());
        if (index >= 0) model.Settings.IntroStep.Value = index + 1; else Follow();
    }

    private Control Halt(TourStop stop, int step)
    {
        void Go(int to) => model.Settings.IntroStep.Value = to;
        Control demo = stop.Page switch { Page.Storage => SpaceDemo(), Page.Duplicates => new TwinDemo(), Page.Apps => AppDemo(), Page.Care => CareDemo(), _ => CleanDemo() };
        return Ui.V(0, Parts.Header(stop.Page.Title(), stop.Text, Buttons.Side(L("Skip", "Überspringen"), () => Go(TourStop.Last))),
            new NightStage(Ui.Z(demo, stop.Page == Page.Care ? null : Ui.Soft(L("Example", "Beispiel"), 11).Right().Bottom().Pad(0, 0, 20, 12))).Pad(32, 0).Fill(),
            Ui.Even(14, stop.Facts.Select((fact, index) => (Control)Ui.Card(Ui.H(12, Ui.Disc(fact.Symbol, 36, 18), Ui.Text(fact.Text, 13, weight: FontWeight.SemiBold, wraps: true).Middle().Fill()).Pad(14)).Arrives(index + 1)).ToArray()).Pad(32, 16, 32, 0),
            Ui.H(10, Intro.Progress(step), Ui.Spacer(), Buttons.Side(L("Back", "Zurück"), () => Go(step - 1)).Escape(), Buttons.Main(L("Next", "Weiter"), () => Go(step + 1)).Enter()).Pad(32, 24));
    }

    // Vorführungen. Alles läuft einmal und bleibt dann stehen.

    private static bool IsStill => Motion.IsStill || Motion.IsReduced;

    /// <summary>Suchen, ansehen, bereinigen, mit denselben drei Schritten wie im echten Ablauf.</summary>
    private static Control CleanDemo()
    {
        var stage = new State<int>(IsStill ? 4 : 1); (string, string, string)[] rows = [("box", L("Caches", "Zwischenspeicher"), L("1.2 GB", "1,2 GB")), ("page", L("Logs", "Protokolle"), "140 MB"), ("hourglass", L("Temporary files", "Temporäre Dateien"), "380 MB")];
        var list = Ui.Rows(rows, row =>
        {
            var amount = Ui.Medium(row.Item3); var index = Array.IndexOf(rows, row); var line = Ui.H(13, new Live(() => new Icon(stage.Value == 4 ? "check" : row.Item1, 17, stage.Value == 4 ? Tone.Good : Tone.Accent), () => stage.Value == 4).Size(20), Ui.Medium(row.Item2).Fill(), amount).Pad(16, 12);
            void Look() { amount.TextDecorations = stage.Peek == 4 ? TextDecorations.Strikethrough : null; }
            if (stage.Peek == 1) line.Opacity = 0;
            stage.Changed += () => { Look(); if (stage.Peek == 2) Motion.Run(line, .3, x => line.Opacity = x, delay: index * .12); };
            Look();
            return line;
        });
        var demo = Ui.H(56, new Live(() => new Stage(stage.Value is 1 or 3 ? Mood.Searching : stage.Value == 4 ? Mood.Content : Mood.Awake, 150, false, Words.Beside), () => stage.Value), Ui.V(18, new Live(() => CleanScreen.StepTrail(stage.Value)), Ui.Card(list)).Size(360).Middle()).Center().Middle();
        if (!IsStill) demo.AttachedToVisualTree += async (_, _) => { foreach (var (next, wait) in new[] { (2, 1.3), (3, 1.9), (4, 1.3) }) { await Task.Delay(TimeSpan.FromSeconds(wait)); stage.Value = next; } };
        return demo.Says(L("Example: scan, review, clean", "Beispiel: suchen, ansehen, bereinigen"));
    }

    /// <summary>Der echte Lichtspeicher mit erfundenen Zahlen.</summary>
    private static Control SpaceDemo()
    {
        var volume = new VolumeInfo(500L << 30, 190L << 30); var hovered = new State<string?>(null);
        Stratum[] whole = [new("offen", L("Home folder", "Benutzerordner"), 180L << 30, Tone.Hex(0xFFC98A), LayerStyle.Beam), new("rest", L("Other", "Übriges"), 130L << 30, Tone.Hex(0x6B78EE), LayerStyle.Sea)],
            folders = [new("videos", "Videos", 74, Tone.Category(StorageCategory.Media)), new("bilder", L("Pictures", "Bilder"), 46, Tone.Category(StorageCategory.Pictures)), new("dokumente", L("Documents", "Dokumente"), 34, Tone.Category(StorageCategory.Documents)), new("downloads", "Downloads", 26, Tone.Category(StorageCategory.Downloads))];
        return Ui.H(38, Ui.H(12, new TideMarks(volume, true).Size(58), new VesselView("ganz", whole, new State<string?>(null), volume.Total, key: "beispiel").Size(84)).Stretch(), new VesselView("ordner", folders, hovered, showsNames: true, key: "beispiel").Fill()).Stretch().AtMost(560, 300).Pad(40, 30).Says(L("Example: storage shown in layers", "Beispiel: der Speicher in Schichten"));
    }

    /// <summary>Ein Programm und was es sonst noch auf dem PC ablegt.</summary>
    private static Control AppDemo()
    {
        var threads = new Threads { Width = 130, Height = 156, Margin = new(10, 0, 10, 30) }; var rests = new StackPanel { Spacing = 12, Margin = new(0, 0, 0, 30) };
        foreach (var (symbol, title) in new[] { ("gear", L("Settings", "Einstellungen")), ("box", L("Caches", "Zwischenspeicher")), ("page", L("Logs", "Protokolle")) }) rests.Children.Add(Ui.Card(Ui.H(12, new Icon(symbol, 17, Tone.Accent).Size(20), Ui.Medium(title)).Pad(16, 0).Middle()).Size(210, 44));
        var demo = Ui.H(0, Ui.V(14, new Border { Width = 104, Height = 104, CornerRadius = new(25), BoxShadow = new(new BoxShadow { Blur = 22, Color = Tone.Hex(0xE8577E, .6) }), Background = Tone.Slope(new(0, 0), new(1, 1), (Tone.Hex(0xFF9F5A), 0), (Tone.Hex(0xD9487E), 1)), Child = new Icon("brush", 48, Tone.White, 1.4).Center() },
            Ui.Bold(L("Paint app", "Malprogramm")).Centered()), threads, rests).Center().Middle();
        if (!IsStill)
        {
            threads.Share = 0; foreach (var rest in rests.Children) rest.Opacity = 0;
            demo.AttachedToVisualTree += (_, _) =>
            {
                Motion.Run(threads, .6, x => threads.Share = x, delay: .45);
                for (var index = 0; index < rests.Children.Count; index++) { var rest = rests.Children[index]; Motion.Run(rest, .3, x => { rest.Opacity = x; rest.RenderTransform = new TranslateTransform(-22 * (1 - x), 0); }, delay: .8 + index * .1); }
            };
        }
        return demo.Says(L("Example: an app with its settings, caches and logs", "Beispiel: ein Programm mit Einstellungen, Zwischenspeicher und Protokollen"));
    }
    private sealed class Threads : Control
    {
        public double Share { get; set { field = value; InvalidateVisual(); } } = 1;
        public override void Render(DrawingContext context)
        {
            double width = Bounds.Width, height = Bounds.Height; var lines = new StreamGeometry();
            using (var draw = lines.Open()) foreach (var end in new[] { 22, height / 2, height - 22 }) { draw.BeginFigure(new(0, height / 2), false); draw.CubicBezierTo(new(width / 2, height / 2), new(width / 2, end), new(width, end)); draw.EndFigure(false); }
            using (context.PushClip(new Rect(-2, 0, (width + 4) * Share, height))) context.DrawGeometry(null, new Pen(Tone.Orbit, 2, lineCap: PenLineCap.Round), lines);
        }
    }

    /// <summary>Die echten Handgriffe aus „Wartung“.</summary>
    private static Control CareDemo()
    {
        var cards = Maintenance.All.Take(4).Select((task, index) => (Control)Ui.Card(Ui.V(12, new Icon(CareScreen.Symbol(task), 21, Tone.Accent).Left(), Ui.V(3, Ui.Text(task.Purpose, 14, weight: FontWeight.SemiBold, wraps: true), Ui.Soft(task.Title))).Pad(18)).Arrives(index)).ToArray();
        return Ui.V(14, Ui.Even(14, cards[0], cards[1]), Ui.Even(14, cards[2], cards[3])).AtMost(580).Middle().Pad(40, 0);
    }
}

/// <summary>Drei gleiche Bilder: Eines bleibt, die Kopien treten zurück.</summary>
internal sealed class TwinDemo : Panel
{
    private readonly (Control Tile, Control Picture, Control Mark)[] tiles;
    public TwinDemo()
    {
        this.Says(L("Example: one picture stays, two copies can go", "Beispiel: Ein Bild bleibt, zwei Kopien können weg"));
        tiles = Enumerable.Range(0, 3).Select(index =>
        {
            var isKept = index == 0; var picture = new Border { Width = 168, Height = 124, CornerRadius = new(14), ClipToBounds = true, BorderThickness = new(1.5), BorderBrush = new SolidColorBrush(Tone.Hex(0xFFFFFF, .5)), Child = new Landscape() };
            var mark = Ui.H(6, new Icon(isKept ? "check" : "dashes", 15, isKept ? Tone.Good : Tone.InkSoft, 2.4), Ui.Bold(isKept ? L("Stays", "Bleibt") : L("Copy", "Kopie"), 13, isKept ? Tone.Good : Tone.InkSoft)).Center();
            return ((Control)Ui.V(14, picture, mark).Center().Middle(), (Control)picture, (Control)mark);
        }).ToArray();
        for (var index = 2; index >= 0; index--) Children.Add(tiles[index].Tile);
        Put(Motion.IsStill || Motion.IsReduced ? 1 : 0);
        if (!Motion.IsStill && !Motion.IsReduced) AttachedToVisualTree += (_, _) => Motion.Run(this, .8, Put, Motion.Springy, .7);
    }
    private void Put(double sorted)
    {
        for (var index = 0; index < 3; index++)
        {
            var (tile, picture, mark) = tiles[index]; var x = -72 + 72 * index + sorted * (-130 + 130 * index); var turn = 5 * index * (1 - sorted);
            tile.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"translate({x:0.##}px,0px) rotate({turn:0.##}deg)")); mark.Opacity = Math.Clamp(sorted, 0, 1);
            if (index > 0) picture.Opacity = 1 - .55 * Math.Clamp(sorted, 0, 1);
        }
    }
    /// <summary>Selbst gezeichnetes Motiv: Sonne über Hügeln.</summary>
    private sealed class Landscape : Control
    {
        public override void Render(DrawingContext context)
        {
            double width = Bounds.Width, height = Bounds.Height;
            context.FillRectangle(Tone.Blend(true, (Tone.Hex(0x4B55C8), 0), (Tone.Hex(0xF3A27C), 1)), new(Bounds.Size));
            context.DrawEllipse(new SolidColorBrush(Tone.Hex(0xFFF1D6)), null, new(width * .6 + 15, height * .3 + 15), 15, 15);
            for (var index = 0; index < 3; index++)
            {
                var hill = new StreamGeometry(); var foot = height * (.62 + .13 * index);
                using (var draw = hill.Open()) { draw.BeginFigure(new(0, height), true); for (var x = 0.0; x <= width; x += 4) draw.LineTo(new(x, foot - 13 * Math.Sin(x / 27 + index * 2.1))); draw.LineTo(new(width, height)); draw.EndFigure(true); }
                context.DrawGeometry(new SolidColorBrush(Tone.Hex(new[] { 0x6A4BB0u, 0x3A2F86u, 0x1C1E52u }[index])), null, hill);
            }
        }
    }
}
