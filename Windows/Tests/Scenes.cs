using SkiaSharp;

namespace AbuCleaner.Tests;

/// <summary>Zeichnet zufällige, aber wiederholbare Bilder. So braucht es keine fremden Fotos.</summary>
static class Scenes
{
    public static byte[] Picture(ulong seed, int width = 1200, int height = 800, float tint = 0, float shift = 0, int quality = 90, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg)
    {
        var state = unchecked(seed * 0x9E3779B97F4A7C15) | 1;
        float Next() { state ^= state << 13; state ^= state >> 7; state ^= state << 17; return state % 1000 / 1000f; }
        SKColor Color(float add = 0) { float r = Math.Min(1, Next() + add), g = Next(), b = Next(); return new((byte)(r * 255), (byte)(g * 255), (byte)(b * 255)); }
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        canvas.Scale(width / 1200f, height / 800f);
        canvas.Clear(Color());
        using var paint = new SKPaint { IsAntialias = true };
        for (var i = 0; i < 26; i++)
        {
            paint.Color = Color(tint);
            float x = Next() * 1100 - 50 + shift, y = Next() * 700 - 50, w = 60 + Next() * 330, h = 60 + Next() * 330;
            var box = new SKRect(x, y, x + w, y + h);
            if (Next() > 0.5f) canvas.DrawOval(box, paint); else canvas.DrawRect(box, paint);
        }
        canvas.Flush();
        using var data = bitmap.Encode(format, quality);
        return data.ToArray();
    }
}
