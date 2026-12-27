using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;

namespace AbuCleaner.App;

public static class DuplicatesScreen
{
    private static AppModel Model => AppModel.Shared;
    private static Control Folder() => Files.FolderMenu(Model.DuplicateFolder.Value, folder => Model.DuplicateFolder.Value = folder);
    /// <summary>Wo und ab welcher Größe gesucht wird.</summary>
    private static Control[] Controls() => [Folder(), Files.ChoiceMenu(L("Minimum size", "Mindestgröße"), Model.DuplicateMinimum, null, Sizes.Select(size => (size, L($"{size.Size()} and up", $"Ab {size.Size()}"))).ToArray())];
    private static readonly long[] Sizes = [100 << 10, 1 << 20, 10 << 20, 100 << 20];

    public static Control Make()
    {
        bool HasExact() => Model.Duplicates.State.Value == ScanState.Done && Model.Duplicates.Value.Value?.Groups.Count > 0;
        bool HasPhotos() => Model.Photos.State.Value == ScanState.Done && Model.Photos.Value.Value?.Groups.Count > 0;
        return Ui.V(0,
            new Live(() => Model.DuplicateTab.Value == DuplicateTab.Exact
                ? Parts.Header(L("Duplicates", "Doppeltes"), L("One copy always stays", "Eine Fassung bleibt immer"), HasExact() ? [.. Controls(), Buttons.Side(L("Scan again", "Neu suchen"), Model.ScanDuplicates)] : [])
                : Parts.Header(L("Duplicates", "Doppeltes"), L("You decide photo by photo", "Du entscheidest Bild für Bild"), HasPhotos() ? [Folder(), Buttons.Side(L("Scan again", "Neu suchen"), Model.ScanPhotos)] : [])),
            Parts.SubBar(new TabPicker<DuplicateTab>(Model.DuplicateTab, (DuplicateTab.Exact, L("Identical files", "Gleiche Dateien")), (DuplicateTab.Photos, L("Similar photos", "Ähnliche Fotos"))), new Live(() =>
                Model.DuplicateTab.Value == DuplicateTab.Exact ? HasExact() ? Ui.Soft(Model.Duplicates.Value.Value!.Groups.Count.Counted(L("group", "Gruppe"), L("groups", "Gruppen")), 13) : null
                : HasPhotos() ? Ui.Soft(L($"{Model.Photos.Value.Value!.Groups.Count.Counted(L("group", "Gruppe"), L("groups", "Gruppen"))} from {Model.Photos.Value.Value.Examined.Counted(L("image", "Bild"), L("images", "Bildern"))}", $"{Model.Photos.Value.Value!.Groups.Count.Counted(L("group", "Gruppe"), L("groups", "Gruppen"))} aus {Model.Photos.Value.Value.Examined.Counted(L("image", "Bild"), L("images", "Bildern"))}"), 13) : null)),
            new Live(() => Model.DuplicateTab.Value == DuplicateTab.Exact ? Exact() : Photos(), () => Model.DuplicateTab.Value, new(0, 14)).Fill());
    }

    // Gleiche Dateien

    private static Control Exact() => Parts.Results(Model.Duplicates, L("Listing files", "Dateien erfassen"), Model.ScanDuplicates,
        () => Parts.Message(L("What do you have twice?", "Was gibt es doppelt?"), actions: [new Live(() => Ui.H(10, Controls())), Buttons.Main(L("Scan", "Suchen"), Model.ScanDuplicates)]), result =>
    {
        var groups = result.Groups; var picks = Model.DuplicateSelection;
        if (groups.Count == 0) return new Live(() => Parts.Message(L($"No duplicates of {Model.DuplicateMinimum.Value.Size()} or more", $"Nichts doppelt ab {Model.DuplicateMinimum.Value.Size()}"), mood: Mood.Content, actions: [.. Controls(), Buttons.Side(L("Scan again", "Neu suchen"), Model.ScanDuplicates)]));
        return Ui.V(0,
            Ui.Scroll(Ui.V(14, Files.Unreadable(result.Unreadable), Ui.Rows(groups, Card, false, 14)).Pad(32, 0, 32, 24)).Fill(),
            new Live(() =>
            {
                var chosen = picks.All;
                return Parts.ActionBar(chosen.Count, groups.Sum(group => group.Savings(chosen)), () => Review(groups), null, L("Remove…", "Entfernen …"),
                    chosen.Count > 0 ? Buttons.Side(L("None", "Keine"), picks.Clear) : null,
                    Buttons.Side(L("Select copies", "Kopien auswählen"), () => picks.Replace(groups.SelectMany(group => group.Files.Where(file => !Fs.Same(file.Path, group.Keeper)).Select(file => file.Path)))).Tip(L("Selects every file in each group except the likely original", "Wählt in jeder Gruppe alle Dateien außer dem wahrscheinlichen Original aus")));
            }));
    });

    private static List<FoundFile> Staying(DuplicateGroup group) => group.Files.Where(file => !Model.DuplicateSelection.Has(file.Path)).ToList();

    private static Control Card(DuplicateGroup group) => Ui.Card(Ui.V(0,
        Ui.Bold($"{group.Files.Count} × {group.BytesEach.Size()}").Pad(16, 11),
        Ui.Divider(),
        Ui.Rows(group.Files.ToList(), file =>
        {
            bool IsLast() => Staying(group) is [var only] && only == file;
            return new SelectRow(Model.DuplicateSelection, file.Path, file.Name, file.Bytes, $"{Model.Places.Short(Path.GetDirectoryName(file.Path)!)} · {file.Modified.Day()}",
                about: () => Explanation.File(Model.Places, file.Path, file.IsInCloud, Model.Places.Short((Staying(group).FirstOrDefault(other => other != file) ?? file).Path)), isLockedNow: IsLast,
                tags: [new Live(() => { _ = Model.DuplicateSelection.All; return IsLast() ? Ui.Tag(L("Stays", "Bleibt"), Tone.Accent) : null; }, () => IsLast()), Files.CloudTag(file)]);
        })));

    private static void Review(IReadOnlyList<DuplicateGroup> groups)
    {
        var items = new List<RemovalItem>(); var files = new List<FoundFile>();
        foreach (var group in groups)
        {
            // Ohne eine Datei, die bleibt, wird aus der Gruppe nichts entfernt.
            if (Staying(group).FirstOrDefault() is not { } keeper) continue;
            foreach (var file in group.Files.Where(file => Model.DuplicateSelection.Has(file.Path)))
            {
                var item = Files.Removal(file, Risk.Low, twin: keeper.Path);
                items.Add(item with { Note = L($"Staying: {Model.Places.Short(keeper.Path)}", $"Es bleibt: {Model.Places.Short(keeper.Path)}") + (item.Note is { } note ? $". {note}" : "") }); files.Add(file);
            }
        }
        Model.Review(new(L("Remove these copies?", "Diese Kopien entfernen?"), items, Files.CloudHint(files)));
    }

    // Ähnliche Fotos nebeneinander, mit Größe und Datum zum Vergleichen

    private static Control Photos() => Parts.Results(Model.Photos, L("Listing photos", "Fotos erfassen"), Model.ScanPhotos,
        () => Parts.Message(L("Which photos look alike?", "Welche Fotos ähneln sich?"), actions: [new Live(Folder), Buttons.Main(L("Compare", "Vergleichen"), Model.ScanPhotos)]), result =>
    {
        var groups = result.Groups; var picks = Model.PhotoSelection;
        if (groups.Count == 0) return Parts.Message(L("No similar photos", "Keine ähnlichen Fotos"), L($"Looked at {result.Examined.Counted(L("image", "Bild"), L("images", "Bilder"))}", $"{result.Examined.Counted(L("image", "Bild"), L("images", "Bilder"))} angesehen"), Mood.Content, actions: [new Live(Folder), Buttons.Side(L("Scan again", "Neu suchen"), Model.ScanPhotos)]);
        return Ui.V(0,
            Ui.Scroll(Ui.V(14, Files.Unreadable(result.Unreadable), Ui.Rows(groups, Card, false, 14)).Pad(32, 0, 32, 24)).Fill(),
            new Live(() =>
            {
                var chosen = picks.All; var selected = groups.SelectMany(group => group.Photos).Where(photo => chosen.Contains(photo.Path)).ToList();
                return Parts.ActionBar(selected.Count, selected.Sum(photo => photo.File.Bytes), () => Review(groups));
            }));
    });

    private static List<PhotoFile> Staying(PhotoGroup group) => group.Photos.Where(photo => !Model.PhotoSelection.Has(photo.Path)).ToList();

    private static void Review(IReadOnlyList<PhotoGroup> groups)
    {
        var items = new List<RemovalItem>();
        foreach (var group in groups)
        {
            if (Staying(group).FirstOrDefault() is not { } keeper) continue;
            foreach (var photo in group.Photos.Where(photo => Model.PhotoSelection.Has(photo.Path)))
            {
                var item = Files.Removal(photo.File, Risk.High, companion: keeper.Path);
                items.Add(item with { Note = L($"Staying: {Model.Places.Short(keeper.Path)}", $"Es bleibt: {Model.Places.Short(keeper.Path)}") + (item.Note is { } note ? $". {note}" : "") });
            }
        }
        Model.Review(new(L("Remove these photos?", "Diese Fotos entfernen?"), items, L("Similar, but not identical. Take a look at them first.", "Ähnlich, aber nicht gleich. Sieh sie dir vorher an.")));
    }

    private static Control Card(PhotoGroup group)
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 14 };
        foreach (var photo in group.Photos) row.Children.Add(Photo(group, photo));
        return Ui.Card(Ui.V(12, Ui.Bold(L($"{group.Photos.Count} similar images", $"{group.Photos.Count} ähnliche Bilder")), new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = row.Pad(0, 0, 0, 6) }).Pad(16));
    }

    private static Control Photo(PhotoGroup group, PhotoFile photo)
    {
        var picks = Model.PhotoSelection; var name = photo.File.Name;
        bool IsLast() => Staying(group) is [var only] && only == photo;
        var frame = new Border { Width = 216, Height = 150, CornerRadius = new(8), ClipToBounds = true, Child = Ui.Busy() }.Tint(Border.BackgroundProperty, Tone.Canvas).Soft(Visual.OpacityProperty, Visual.RenderTransformProperty);
        async void Load(object? sender, VisualTreeAttachmentEventArgs e)
        {
            frame.AttachedToVisualTree -= Load;
            var picture = await Task.Run(() => Images.Read(photo.Path, 432));
            frame.Child = picture is null ? new Icon("photo", 30, Tone.InkSoft, 1.3).Center().Middle() : new Image { Source = picture, Stretch = Stretch.Uniform, Margin = new(4) };
        }
        frame.AttachedToVisualTree += Load;
        var check = new Check(picks.Has(photo.Path), L($"Select {name}", $"{name} auswählen"), on => picks.Set(photo.Path, on));
        return Ui.V(6,
            new Tap(frame, () => Model.Preview.Value = photo.Path).Tip(L("View larger", "Groß ansehen")).Says(L($"Preview {name}", $"Vorschau von {name}")),
            Ui.H(6, check, Ui.Medium(name, 12).Tip(name).Fill(), new AboutButton(name, photo.Path, () => Explanation.File(Model.Places, photo.Path, photo.File.IsInCloud, companion: Staying(group).FirstOrDefault(other => other != photo)?.File.Name)),
                Buttons.Symbol("folder", L($"Show {name} in Explorer", $"{name} im Explorer zeigen"), () => SystemBridge.Reveal(photo.Path))),
            Ui.Soft($"{photo.Width} × {photo.Height}, {photo.File.Bytes.Size()}", 11).Tip(L($"Modified {photo.File.Modified.Day()}", $"Geändert am {photo.File.Modified.Day()}")),
            new Live(() =>
            {
                _ = picks.All; var isOn = picks.Has(photo.Path);
                check.IsEnabled = !IsLast(); if (check.IsChecked != isOn) check.IsChecked = isOn;
                frame.BorderThickness = new(isOn ? 2 : 1); frame.Tint(Border.BorderBrushProperty, isOn ? Tone.Alert : Tone.Line); frame.Opacity = isOn ? .6 : 1;
                frame.RenderTransform = TransformOperations.Parse(isOn && !Motion.IsReduced ? "scale(0.96)" : "scale(1)");
                return Ui.H(6, Fs.Same(photo.Path, group.Best) ? Ui.Tag(L("Highest resolution", "Größte Auflösung"), Tone.Accent) : null, IsLast() ? Ui.Tag(L("Stays", "Bleibt"), Tone.Accent) : null, Files.CloudTag(photo.File)).Left().Size(height: 20);
            })).Size(216).Top();
    }
}

/// <summary>Bilder aus Dateien, mit den Farben und der Drehung aus der Kamera.</summary>
public static class Images
{
    public static Bitmap? Read(string path, int size)
    {
        try
        {
            using var picture = Pictures.Load(path, size, out _, out _);
            if (picture is null) return null;
            using var data = SkiaSharp.SKImage.FromBitmap(picture).Encode(SkiaSharp.SKEncodedImageFormat.Png, 90);
            using var stream = data.AsStream();
            return new Bitmap(stream);
        }
        catch (Exception) { return null; }
    }
}
