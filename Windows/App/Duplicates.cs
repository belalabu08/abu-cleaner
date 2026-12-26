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
    private static Control[] Controls() => [Folder(), Files.ChoiceMenu("Mindestgröße", Model.DuplicateMinimum, null, Sizes.Select(size => (size, $"Ab {size.Size()}")).ToArray())];
    private static readonly long[] Sizes = [100 << 10, 1 << 20, 10 << 20, 100 << 20];

    public static Control Make()
    {
        bool HasExact() => Model.Duplicates.State.Value == ScanState.Done && Model.Duplicates.Value.Value?.Groups.Count > 0;
        bool HasPhotos() => Model.Photos.State.Value == ScanState.Done && Model.Photos.Value.Value?.Groups.Count > 0;
        return Ui.V(0,
            new Live(() => Model.DuplicateTab.Value == DuplicateTab.Exact
                ? Parts.Header("Doppeltes", "Eine Fassung bleibt immer", HasExact() ? [.. Controls(), Buttons.Side("Neu suchen", Model.ScanDuplicates)] : [])
                : Parts.Header("Doppeltes", "Du entscheidest Bild für Bild", HasPhotos() ? [Folder(), Buttons.Side("Neu suchen", Model.ScanPhotos)] : [])),
            Parts.SubBar(new TabPicker<DuplicateTab>(Model.DuplicateTab, (DuplicateTab.Exact, "Gleiche Dateien"), (DuplicateTab.Photos, "Ähnliche Fotos")), new Live(() =>
                Model.DuplicateTab.Value == DuplicateTab.Exact ? HasExact() ? Ui.Soft(Model.Duplicates.Value.Value!.Groups.Count.Counted("Gruppe", "Gruppen"), 13) : null
                : HasPhotos() ? Ui.Soft($"{Model.Photos.Value.Value!.Groups.Count.Counted("Gruppe", "Gruppen")} aus {Model.Photos.Value.Value.Examined.Counted("Bild", "Bildern")}", 13) : null)),
            new Live(() => Model.DuplicateTab.Value == DuplicateTab.Exact ? Exact() : Photos(), () => Model.DuplicateTab.Value, new(0, 14)).Fill());
    }

    // Gleiche Dateien

    private static Control Exact() => Parts.Results(Model.Duplicates, "Dateien erfassen", Model.ScanDuplicates,
        () => Parts.Message("Was gibt es doppelt?", actions: [new Live(() => Ui.H(10, Controls())), Buttons.Main("Suchen", Model.ScanDuplicates)]), result =>
    {
        var groups = result.Groups; var picks = Model.DuplicateSelection;
        if (groups.Count == 0) return new Live(() => Parts.Message($"Nichts doppelt ab {Model.DuplicateMinimum.Value.Size()}", mood: Mood.Content, actions: [.. Controls(), Buttons.Side("Neu suchen", Model.ScanDuplicates)]));
        return Ui.V(0,
            Ui.Scroll(Ui.V(14, Files.Unreadable(result.Unreadable), Ui.Rows(groups, Card, false, 14)).Pad(32, 0, 32, 24)).Fill(),
            new Live(() =>
            {
                var chosen = picks.All;
                return Parts.ActionBar(chosen.Count, groups.Sum(group => group.Savings(chosen)), () => Review(groups), null, "Entfernen …",
                    chosen.Count > 0 ? Buttons.Side("Keine", picks.Clear) : null,
                    Buttons.Side("Kopien auswählen", () => picks.Replace(groups.SelectMany(group => group.Files.Where(file => !Fs.Same(file.Path, group.Keeper)).Select(file => file.Path)))).Tip("Wählt in jeder Gruppe alle Dateien außer dem wahrscheinlichen Original aus"));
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
                tags: [new Live(() => { _ = Model.DuplicateSelection.All; return IsLast() ? Ui.Tag("Bleibt", Tone.Accent) : null; }, () => IsLast()), Files.CloudTag(file)]);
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
                items.Add(item with { Note = $"Es bleibt: {Model.Places.Short(keeper.Path)}" + (item.Note is { } note ? $". {note}" : "") }); files.Add(file);
            }
        }
        Model.Review(new("Diese Kopien entfernen?", items, Files.CloudHint(files)));
    }

    // Ähnliche Fotos nebeneinander, mit Größe und Datum zum Vergleichen

    private static Control Photos() => Parts.Results(Model.Photos, "Fotos erfassen", Model.ScanPhotos,
        () => Parts.Message("Welche Fotos ähneln sich?", actions: [new Live(Folder), Buttons.Main("Vergleichen", Model.ScanPhotos)]), result =>
    {
        var groups = result.Groups; var picks = Model.PhotoSelection;
        if (groups.Count == 0) return Parts.Message("Keine ähnlichen Fotos", $"{result.Examined.Counted("Bild", "Bilder")} angesehen", Mood.Content, actions: [new Live(Folder), Buttons.Side("Neu suchen", Model.ScanPhotos)]);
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
                items.Add(item with { Note = $"Es bleibt: {Model.Places.Short(keeper.Path)}" + (item.Note is { } note ? $". {note}" : "") });
            }
        }
        Model.Review(new("Diese Fotos entfernen?", items, "Ähnlich, aber nicht gleich. Sieh sie dir vorher an."));
    }

    private static Control Card(PhotoGroup group)
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 14 };
        foreach (var photo in group.Photos) row.Children.Add(Photo(group, photo));
        return Ui.Card(Ui.V(12, Ui.Bold($"{group.Photos.Count} ähnliche Bilder"), new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = row.Pad(0, 0, 0, 6) }).Pad(16));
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
        var check = new Check(picks.Has(photo.Path), $"{name} auswählen", on => picks.Set(photo.Path, on));
        return Ui.V(6,
            new Tap(frame, () => Model.Preview.Value = photo.Path).Tip("Groß ansehen").Says($"Vorschau von {name}"),
            Ui.H(6, check, Ui.Medium(name, 12).Tip(name).Fill(), new AboutButton(name, photo.Path, () => Explanation.File(Model.Places, photo.Path, photo.File.IsInCloud, companion: Staying(group).FirstOrDefault(other => other != photo)?.File.Name)),
                Buttons.Symbol("folder", $"{name} im Explorer zeigen", () => SystemBridge.Reveal(photo.Path))),
            Ui.Soft($"{photo.Width} × {photo.Height}, {photo.File.Bytes.Size()}", 11).Tip($"Geändert am {photo.File.Modified.Day()}"),
            new Live(() =>
            {
                _ = picks.All; var isOn = picks.Has(photo.Path);
                check.IsEnabled = !IsLast(); if (check.IsChecked != isOn) check.IsChecked = isOn;
                frame.BorderThickness = new(isOn ? 2 : 1); frame.Tint(Border.BorderBrushProperty, isOn ? Tone.Alert : Tone.Line); frame.Opacity = isOn ? .6 : 1;
                frame.RenderTransform = TransformOperations.Parse(isOn && !Motion.IsReduced ? "scale(0.96)" : "scale(1)");
                return Ui.H(6, Fs.Same(photo.Path, group.Best) ? Ui.Tag("Größte Auflösung", Tone.Accent) : null, IsLast() ? Ui.Tag("Bleibt", Tone.Accent) : null, Files.CloudTag(photo.File)).Left().Size(height: 20);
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
