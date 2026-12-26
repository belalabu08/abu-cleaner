using System.Buffers.Binary;
using AbuCleaner.App;
using SkiaSharp;

namespace AbuCleaner.UiTests;

internal static class Artwork
{
    /// <summary>Das Bild links im Installer: Nachthimmel mit dem Lichtkern. NSIS liest nur BMP.</summary>
    public static byte[] Side(int width, int height)
    {
        using var picture = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque)); using var canvas = new SKCanvas(picture);
        using var night = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(width * .7f, height), [new SKColor(0xFF2B2A8C), new SKColor(0xFF11103F), new SKColor(0xFF0A2540)], [0, .55f, 1], SKShaderTileMode.Clamp) };
        canvas.DrawRect(0, 0, width, height, night);
        var middle = new SKPoint(width / 2f, height * .4f);
        using var glow = new SKPaint { Shader = SKShader.CreateRadialGradient(middle, width * .75f, [new SKColor(0x80FFB07A), new SKColor(0x40717CFF), new SKColor(0x00717CFF)], [0, .45f, 1], SKShaderTileMode.Clamp) };
        canvas.DrawRect(0, 0, width, height, glow);
        using var tile = LightCore.Tile(180); canvas.DrawBitmap(tile, middle.X - 90, middle.Y - 90);
        canvas.Flush();

        int row = (width * 3 + 3) / 4 * 4, start = 54; var file = new byte[start + row * height]; var head = file.AsSpan();
        head[0] = (byte)'B'; head[1] = (byte)'M'; BinaryPrimitives.WriteInt32LittleEndian(head[2..], file.Length); BinaryPrimitives.WriteInt32LittleEndian(head[10..], start); BinaryPrimitives.WriteInt32LittleEndian(head[14..], 40);
        BinaryPrimitives.WriteInt32LittleEndian(head[18..], width); BinaryPrimitives.WriteInt32LittleEndian(head[22..], height); BinaryPrimitives.WriteInt16LittleEndian(head[26..], 1); BinaryPrimitives.WriteInt16LittleEndian(head[28..], 24);
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
        {
            var color = picture.GetPixel(x, y); var at = start + (height - 1 - y) * row + x * 3;
            file[at] = color.Blue; file[at + 1] = color.Green; file[at + 2] = color.Red;
        }
        return file;
    }
}
