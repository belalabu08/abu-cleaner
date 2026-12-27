using System.Numerics;
using SkiaSharp;

namespace AbuCleaner.Core;

public sealed record PhotoFile(FoundFile File, int Width, int Height)
{
    public string Path => File.Path;
    public long Pixels => (long)Width * Height;
}
/// <param name="Best">Höchste Auflösung, danach größte Datei. Nur ein Hinweis, keine Vorauswahl.</param>
public sealed record PhotoGroup(IReadOnlyList<PhotoFile> Photos, string Best);
public sealed record PhotoResult(IReadOnlyList<PhotoGroup> Groups, int Examined, int Unreadable);

/// <summary>
/// Findet Serienaufnahmen und bearbeitete Fassungen desselben Bildes, vollständig auf diesem PC.
/// Zwei unabhängige Verfahren müssen übereinstimmen: der grobe Helligkeitsverlauf und der Vergleich von
/// Aufbau und Farben. Im Zweifel wird nichts gemeldet.
/// </summary>
public sealed class SimilarPhotoScanner(Places places)
{
    public static readonly HashSet<string> Formats = new(StringComparer.OrdinalIgnoreCase) { "jpg", "jpeg", "png", "webp", "bmp", "gif", "tif", "tiff", "heic", "heif" };
    public const int HashDistance = 14;
    /// <summary>Übereinstimmung des Aufbaus von −1 bis 1 und mittlerer Farbabstand von 0 bis 1.</summary>
    public const double Structure = 0.86, FlatStructure = 0.97, Color = 0.09, FlatColor = 0.03;

    private sealed record Candidate(PhotoFile Photo, ulong Hash, PhotoPrint Print) { public double Ratio => Photo.Width / (double)Math.Max(1, Photo.Height); }

    public PhotoResult Scan(string root, ScanMeter meter, CancellationToken cancel = default)
    {
        meter.Phase(P("Listing photos", "Fotos erfassen"));
        var found = new List<(string Path, FileFacts Facts)>();
        var unreadable = new PersonalFileFinder(places).Files(root, 25_000, DuplicateScanner.SkippedFolders, meter, (path, facts) =>
        {
            if (Formats.Contains(SafetyPolicy.Extension(path))) found.Add((path, facts));
        }, cancel);
        meter.Update(now => now with { Phase = P("Comparing photos", "Fotos vergleichen"), Fraction = 0 });

        var described = new Candidate?[found.Count];
        var done = 0;
        Parallel.For(0, found.Count, new ParallelOptions { CancellationToken = cancel, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, index =>
        {
            described[index] = Describe(found[index].Path, found[index].Facts);
            var count = Interlocked.Increment(ref done);
            meter.Update(now => now with { Fraction = Math.Max(now.Fraction ?? 0, count / (double)found.Count * 0.9), Location = found[index].Path });
        });
        // Exakte Kopien gehören zu den Duplikaten und werden hier nur einmal betrachtet.
        var content = new HashSet<string>();
        var candidates = described.Where(item => item is not null).Select(item => item!)
            .Where(item => ContentHash.Edges(item.Photo.Path, item.Photo.File.Stamp.Size) is { } hash && content.Add($"{item.Photo.File.Stamp.Size}-{hash}"))
            .OrderByDescending(item => item.Photo.Pixels).ThenByDescending(item => item.Photo.File.Bytes).ToList();

        var used = new bool[candidates.Count];
        var groups = new List<PhotoGroup>();
        for (var seed = 0; seed < candidates.Count; seed++)
        {
            cancel.ThrowIfCancellationRequested();
            if (used[seed]) continue;
            var a = candidates[seed];
            var members = new List<PhotoFile> { a.Photo };
            for (var other = seed + 1; other < candidates.Count; other++)
            {
                if (used[other] || !AreSimilar(a, candidates[other])) continue;
                members.Add(candidates[other].Photo);
                used[other] = true;
            }
            if (members.Count > 1) groups.Add(new(members, members[0].Path));
            meter.Update(now => now with { Fraction = 0.9 + 0.1 * (seed + 1) / candidates.Count });
        }
        return new(groups.OrderByDescending(group => group.Photos.Skip(1).Sum(photo => photo.File.Bytes)).ToList(), found.Count, unreadable);
    }

    private static bool AreSimilar(Candidate a, Candidate b)
    {
        if (BitOperations.PopCount(a.Hash ^ b.Hash) > HashDistance || Math.Abs(a.Ratio - b.Ratio) >= 0.05 * a.Ratio) return false;
        // Flächige Bilder ohne Struktur sehen für beide Verfahren schnell gleich aus.
        var flat = BitOperations.PopCount(a.Hash) is < 8 or > 56;
        var (structure, color) = a.Print.Compare(b.Print);
        return structure >= (flat ? FlatStructure : Structure) && color <= (flat ? FlatColor : Color);
    }

    private static Candidate? Describe(string path, FileFacts facts)
    {
        using var picture = Pictures.Load(path, 160, out var width, out var height);
        if (picture is null || Math.Min(width, height) < 200) return null;
        return new(new(FoundFile.Of(path, facts), width, height), Fingerprint(picture), PhotoPrint.Of(picture));
    }

    /// <summary>Helligkeitsverlauf auf 9×8 Feldern: unempfindlich gegen Größe, Kompression und leichte Farbänderungen.</summary>
    public static ulong Fingerprint(SKBitmap picture)
    {
        var light = PhotoPrint.Shrink(picture, 9, 8);
        ulong hash = 0;
        for (var y = 0; y < 8; y++)
            for (var x = 0; x < 8; x++) hash = hash << 1 | (light[y * 9 + x].Light > light[y * 9 + x + 1].Light ? 1ul : 0);
        return hash;
    }
}

/// <summary>Aufbau (Helligkeit auf 24×24 Feldern) und Farben (6×6 Felder) eines Bildes.</summary>
public sealed class PhotoPrint
{
    private const int Side = 24, Tint = 6, Shift = 2;
    private readonly float[] light = new float[Side * Side];
    private readonly (float U, float V)[] tint = new (float, float)[Tint * Tint];

    public static PhotoPrint Of(SKBitmap picture)
    {
        var print = new PhotoPrint();
        var fine = Shrink(picture, Side, Side);
        for (var i = 0; i < fine.Length; i++) print.light[i] = fine[i].Light;
        var coarse = Shrink(picture, Tint, Tint);
        for (var i = 0; i < coarse.Length; i++) print.tint[i] = (coarse[i].U, coarse[i].V);
        return print;
    }

    public readonly record struct Cell(float Light, float U, float V);

    /// <summary>Mittelt die Bildpunkte je Feld. Damit zählt jeder Bildpunkt genau einmal.</summary>
    public static Cell[] Shrink(SKBitmap picture, int columns, int rows)
    {
        var sums = new (double R, double G, double B, int Count)[columns * rows];
        var pixels = picture.GetPixelSpan();
        var stride = picture.RowBytes;
        for (var y = 0; y < picture.Height; y++)
            for (var x = 0; x < picture.Width; x++)
            {
                var at = y * stride + x * 4;
                ref var cell = ref sums[y * rows / picture.Height * columns + x * columns / picture.Width];
                cell.B += pixels[at]; cell.G += pixels[at + 1]; cell.R += pixels[at + 2]; cell.Count++;
            }
        return sums.Select(cell =>
        {
            double count = Math.Max(1, cell.Count) * 255.0, r = cell.R / count, g = cell.G / count, b = cell.B / count;
            var light = 0.299 * r + 0.587 * g + 0.114 * b;
            return new Cell((float)light, (float)(b - light), (float)(r - light));
        }).ToArray();
    }

    /// <summary>Kleine Verschiebungen zwischen zwei Aufnahmen werden ausprobiert, das beste Ergebnis zählt.</summary>
    public (double Structure, double Color) Compare(PhotoPrint other)
    {
        var best = -1.0;
        for (var dy = -Shift; dy <= Shift; dy++)
            for (var dx = -Shift; dx <= Shift; dx++) best = Math.Max(best, Correlation(other, dx, dy));
        var color = 0.0;
        for (var i = 0; i < tint.Length; i++) color += Math.Abs(tint[i].U - other.tint[i].U) + Math.Abs(tint[i].V - other.tint[i].V);
        return (best, color / tint.Length);
    }

    private double Correlation(PhotoPrint other, int dx, int dy)
    {
        double sumA = 0, sumB = 0, aa = 0, bb = 0, ab = 0;
        var count = 0;
        for (var y = Math.Max(0, -dy); y < Math.Min(Side, Side - dy); y++)
            for (var x = Math.Max(0, -dx); x < Math.Min(Side, Side - dx); x++)
            {
                double a = light[y * Side + x], b = other.light[(y + dy) * Side + x + dx];
                sumA += a; sumB += b; aa += a * a; bb += b * b; ab += a * b; count++;
            }
        double varA = aa - sumA * sumA / count, varB = bb - sumB * sumB / count;
        // Einfarbige Flächen haben keinen Aufbau, der sich vergleichen ließe.
        if (varA < 1e-3 || varB < 1e-3) return varA < 1e-3 && varB < 1e-3 ? 1 : -1;
        return (ab - sumA * sumB / count) / Math.Sqrt(varA * varB);
    }
}

/// <summary>Lädt verkleinerte Bilder. HEIC und TIFF liest Windows selbst, HEIC nur mit installierter HEIF-Erweiterung.</summary>
public static class Pictures
{
    /// <param name="width">Breite des Originals, so gedreht, wie es gezeigt wird</param>
    public static SKBitmap? Load(string path, int size, out int width, out int height)
    {
        width = height = 0;
        try
        {
            if (SafetyPolicy.Extension(path).ToLowerInvariant() is "tif" or "tiff" or "heic" or "heif")
                return OperatingSystem.IsWindows() ? WindowsPictures.Load(path, size, out width, out height) : null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var codec = SKCodec.Create(stream);
            if (codec is null) return null;
            var info = codec.Info;
            var scale = Math.Min(1f, size / (float)Math.Max(info.Width, info.Height));
            // JPEG lässt sich beim Lesen gleich verkleinern. Das spart bei großen Fotos fast die ganze Arbeit.
            var near = codec.GetScaledDimensions(Math.Max(scale, 0.01f));
            using var raw = new SKBitmap(new SKImageInfo(near.Width, near.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            if (codec.GetPixels(raw.Info, raw.GetPixels()) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) return null;
            var turned = codec.EncodedOrigin >= SKEncodedOrigin.LeftTop;
            (width, height) = turned ? (info.Height, info.Width) : (info.Width, info.Height);
            return Fit(raw, size, codec.EncodedOrigin);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    internal static SKBitmap Fit(SKBitmap raw, int size, SKEncodedOrigin origin)
    {
        var turned = origin >= SKEncodedOrigin.LeftTop;
        var scale = Math.Min(1f, size / (float)Math.Max(raw.Width, raw.Height));
        int w = Math.Max(1, (int)Math.Round(raw.Width * scale)), h = Math.Max(1, (int)Math.Round(raw.Height * scale));
        var result = new SKBitmap(new SKImageInfo(turned ? h : w, turned ? w : h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        // Drehung und Spiegelung laut Kamera
        var turn = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1), SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1), SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1), SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1), _ => SKMatrix.Identity,
        };
        canvas.SetMatrix(turn);
        using var image = SKImage.FromBitmap(raw);
        canvas.DrawImage(image, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        canvas.Flush();
        return result;
    }
}
