using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AbuCleaner.App;

public sealed class MainWindow : Window
{
    private readonly AppModel model = AppModel.Shared;
    private readonly LightState light = new();
    private readonly Panel layers = new(); private readonly Control room;
    private readonly State<Page> home; private readonly State<bool> isDropping = new(false);
    /// <summary>Wirklich beenden, statt nur das Fenster zu schließen.</summary>
    public bool IsLeaving;

    private TourStop? Stop => model.Settings.IntroDone.Value ? null : TourStop.At(model.Settings.IntroStep.Value);

    public MainWindow()
    {
        Title = "Abu Cleaner"; Width = 1140; Height = 760; MinWidth = 1000; MinHeight = 660; WindowStartupLocation = WindowStartupLocation.CenterScreen; FontFamily = Ui.Face; FontSize = 13;
        ExtendClientAreaToDecorationsHint = true; ExtendClientAreaTitleBarHeightHint = 34;
        this.Tint(BackgroundProperty, Tone.Canvas);
        home = new(model.Page.Peek.Home()); model.Page.Changed += () => home.Value = model.Page.Peek.Home();
        // Die drei Hauptansichten: Einführung, Rundgang mit echter Seitenleiste, die App.
        var content = new Live(() => model.Settings.IntroDone.Value ? Main() : Stop is not null ? new Tour() : Intro.Make(), View, new(0, 0));
        room = Ui.Z(new LightField(light), content);
        room.SetValue(LightState.Property, light); light.Root = room;
        void Shore() => light.Edge = View() == "einführung" ? Intro.Night : Sidebar.Wide - 12;
        model.Settings.IntroDone.Changed += Shore; model.Settings.IntroStep.Changed += Shore; Shore();

        layers.Children.Add(Layer(() => model.Flow.Value is Flow.None ? null : new Overlay(Sheets.Removal(), model.Flow.Peek is Flow.Working ? null : () => { if (model.Flow.Peek is not Flow.Working) model.CloseFlow(); }), () => model.Flow.Value is Flow.None));
        layers.Children.Add(Layer(() => model.ShowsSettings.Value ? new Overlay(new Live(Sheets.Settings), () => model.ShowsSettings.Value = false) : null));
        layers.Children.Add(Layer(() => model.Inspected.Value.Count > 0 ? new Overlay(Sheets.Inspect(model.Inspected.Value), () => model.Inspected.Value = []) : null));
        layers.Children.Add(Layer(() => model.Asks.Value is { } question ? new Overlay(Sheets.Ask(question), () => model.Asks.Value = null) : null));
        layers.Children.Add(Layer(() => model.Alert.Value is { } text ? new Overlay(Sheets.Alert(text), () => model.Alert.Value = null) : null));
        layers.Children.Add(Layer(() => model.Preview.Value is { } path ? new Overlay(Sheets.Preview(path), () => model.Preview.Value = null) : null));
        Content = Ui.Z(room, layers);

        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, (_, e) => { var fits = e.DataTransfer.Contains(DataFormat.File) && Top() is null; e.DragEffects = fits ? DragDropEffects.Copy : DragDropEffects.None; isDropping.Value = fits && model.Settings.IntroDone.Peek; });
        DragDrop.AddDragLeaveHandler(this, (_, _) => isDropping.Value = false);
        DragDrop.AddDropHandler(this, (_, e) => { isDropping.Value = false; if (Top() is null && e.DataTransfer.TryGetFiles() is { } files) model.Inspect(files.Select(file => file.Path.LocalPath)); });
        Activated += (_, _) => { Motion.Refresh(); model.RefreshVolume(); _ = model.LoadTrash(); };
        Opened += (_, _) => TidyBar();
        AddHandler(KeyDownEvent, Pressed, Avalonia.Interactivity.RoutingStrategies.Bubble);
    }

    /// <summary>Der Name steht schon in der Seitenleiste, und einen Vollbildknopf haben Programme unter Windows sonst nicht.</summary>
    private void TidyBar()
    {
        Visual top = this; while (top.GetVisualParent() is { } up) top = up;
        foreach (var part in top.GetVisualDescendants().OfType<Control>().Where(part => part.Name is "PART_FullScreenButton" or "PART_TitleTextPanel")) part.IsVisible = false;
    }

    private string View() => model.Settings.IntroDone.Value ? "app" : Stop is not null ? "rundgang" : "einführung";

    /// <summary>Jede Fläche entsteht nur dann neu, wenn sie sich wirklich öffnet. Ihr Inhalt wechselt innen.</summary>
    private static Control Layer(Func<Control?> build, Func<bool>? isClosed = null)
    {
        if (isClosed is null) return new Live(build);
        var closed = new State<bool>(true); Control? shown = null; Language? spoken = null; var language = AppModel.Shared.Settings.Language;
        return Ui.Z(new Live(() => { closed.Value = isClosed(); return null; }), new Live(() => { if (closed.Value) return shown = null; if (spoken != language.Value) { spoken = language.Value; shown = null; } return shown ??= build(); }));
    }

    private Control Main() => Ui.Z(
        Ui.H(0, new Sidebar(), new Live(() => home.Value switch
        {
            Page.Overview => OverviewScreen.Make(), Page.Storage => StorageScreen.Make(), Page.Duplicates => DuplicatesScreen.Make(), Page.Apps => AppsScreen.Make(), Page.Care => CareScreen.Make(), Page.History => HistoryScreen.Make(), _ => CleanScreen.Make(),
        }, () => home.Value, new(-26, 0)).Fill()).Stretch(),
        new Live(() => !isDropping.Value ? null : Ui.H(0, new Panel { Width = Sidebar.Wide }, Ui.Z(new Border { Margin = new(0, 34, 0, 0) }.Tint(Border.BackgroundProperty, Tone.Canvas),
            new NightStage(Ui.V(14, new Stage(Mood.Searching, 150, false).Pad(0, 0, 0, 20), Ui.Display(L("Drop to inspect", "Loslassen"), 20).Centered()).Middle()).Pad(32, 48, 32, 28)).Fill()).Stretch()));

    // Tasten gelten immer für die oberste Fläche

    private Overlay? Top() => layers.GetVisualDescendants().OfType<Overlay>().LastOrDefault();

    private void Pressed(object? sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        var top = Top();
        if (e.Key is Key.Enter or Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            var button = ((Visual?)top ?? room).GetVisualDescendants().OfType<Button>().LastOrDefault(button => (button.GetValue(Buttons.KeyProperty) == e.Key || e.Key == Key.Escape && button.GetValue(Buttons.AlsoEscapesProperty)) && button.IsEffectivelyVisible && button.IsEffectivelyEnabled);
            if (button is not null) { e.Handled = true; button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); }
            else if (e.Key == Key.Escape && top?.Dismiss is { } dismiss) { e.Handled = true; dismiss(); }
            return;
        }
        if (top is not null || e.KeyModifiers != KeyModifiers.Control || !model.Settings.IntroDone.Peek) return;
        e.Handled = true;
        switch (e.Key)
        {
            case >= Key.D1 and <= Key.D8: model.Open((Page)(e.Key - Key.D1)); break;
            case Key.U: model.Open(Page.Overview); if (!model.IsAnalyzing.Peek) model.Analyze(); break;
            case Key.OemComma: model.ShowsSettings.Value = true; break;
            default: e.Handled = false; break;
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown) return;
        var isWorking = model.Guide.IsCleaning || model.Flow.Peek is Flow.Working;
        if (!IsLeaving && model.Settings.ShowsTray.Peek && SystemBridge.IsInTray) { e.Cancel = true; Hide(); return; }
        // Mitten im Aufräumen bliebe sonst unklar, was schon im Papierkorb liegt.
        if (isWorking) { e.Cancel = true; IsLeaving = false; Show(); model.Alert.Value = L("Abu Cleaner is still cleaning up. Wait a moment or stop it.", "Abu Cleaner räumt gerade auf. Warte kurz oder halte es an."); }
    }
}
