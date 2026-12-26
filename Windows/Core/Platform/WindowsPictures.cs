using System.Runtime.InteropServices;
using SkiaSharp;

namespace AbuCleaner.Core;

/// <summary>
/// Bildformate, die nur Windows lesen kann (Windows Imaging Component). Die wenigen Aufrufe gehen direkt über die
/// Funktionstabelle der Schnittstellen, das spart ein ganzes Paket.
/// </summary>
internal static unsafe partial class WindowsPictures
{
    public static SKBitmap? Load(string path, int size, out int width, out int height)
    {
        width = height = 0;
        CoInitializeEx(0, 0);
        nint factory = 0, decoder = 0, frame = 0, scaler = 0, converter = 0;
        try
        {
            if (CoCreateInstance(new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a"), 0, 1, new Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), out factory) < 0) return null;
            nint made;
            // IWICImagingFactory::CreateDecoderFromFilename, nur lesen, Angaben erst bei Bedarf
            fixed (char* name = path)
                if (((delegate* unmanaged[Stdcall]<nint, char*, Guid*, uint, int, nint*, int>)Slot(factory, 3))(factory, name, null, 0x8000_0000, 0, &made) < 0) return null;
            decoder = made;
            if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(decoder, 13))(decoder, 0, &made) < 0) return null;
            frame = made;
            uint w, h;
            if (((delegate* unmanaged[Stdcall]<nint, uint*, uint*, int>)Slot(frame, 3))(frame, &w, &h) < 0 || w == 0 || h == 0) return null;
            (width, height) = ((int)w, (int)h);
            var scale = Math.Min(1.0, size / (double)Math.Max(w, h));
            uint sw = Math.Max(1, (uint)Math.Round(w * scale)), sh = Math.Max(1, (uint)Math.Round(h * scale));
            if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(factory, 11))(factory, &made) < 0) return null;
            scaler = made;
            // 3: mittelt die Bildpunkte beim Verkleinern
            if (((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, int, int>)Slot(scaler, 8))(scaler, frame, sw, sh, 3) < 0) return null;
            if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(factory, 10))(factory, &made) < 0) return null;
            converter = made;
            var format = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc910"); // 32 Bit, BGRA, Farben mit Deckkraft verrechnet
            if (((delegate* unmanaged[Stdcall]<nint, nint, Guid*, int, nint, double, int, int>)Slot(converter, 8))(converter, scaler, &format, 0, 0, 0, 0) < 0) return null;
            var result = new SKBitmap(new SKImageInfo((int)sw, (int)sh, SKColorType.Bgra8888, SKAlphaType.Premul));
            if (((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, byte*, int>)Slot(converter, 7))(converter, 0, (uint)result.RowBytes, (uint)result.ByteCount, (byte*)result.GetPixels()) >= 0) return result;
            result.Dispose();
            return null;
        }
        finally { foreach (var part in new[] { converter, scaler, frame, decoder, factory }) if (part != 0) Marshal.Release(part); }
    }

    private static void* Slot(nint part, int index) => (*(void***)part)[index];
    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint model);
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid wanted, out nint result);
}
