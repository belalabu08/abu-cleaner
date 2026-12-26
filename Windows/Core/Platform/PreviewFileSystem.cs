#if PREVIEW
using System.Runtime.InteropServices;

namespace AbuCleaner.Core;

/// <summary>Nur zum Entwickeln: lässt Oberfläche und Tests auch auf einem Mac laufen. Fehlt im Windows-Programm.</summary>
public sealed unsafe partial class PreviewFileSystem : IFileSystem
{
    public FileFacts? Stat(string path)
    {
        var raw = stackalloc byte[160];
        if (lstat(path, raw) != 0) return null;
        var kind = *(ushort*)(raw + 4) & 0xF000;
        var folder = kind == 0x4000;
        var flags = *(uint*)(raw + 116);
        var modified = (*(long*)(raw + 48) + 11_644_473_600) * 10_000_000 + *(long*)(raw + 56) / 100;
        return new((ulong)*(int*)raw, *(ulong*)(raw + 8), folder, kind == 0xA000, (flags & 0x4000_0000) != 0,
            Path.GetFileName(path).StartsWith('.') || (flags & 0x8000) != 0, false, folder ? 0 : *(long*)(raw + 96), folder ? 0 : *(long*)(raw + 104) * 512, modified);
    }

    public List<(string, FileFacts)>? List(string folder)
    {
        try
        {
            var list = new List<(string, FileFacts)>();
            foreach (var path in Directory.EnumerateFileSystemEntries(folder, "*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
                if (Path.GetFileName(path) is var name && name != ".DS_Store" && Stat(path) is { } facts) list.Add((name, facts));
            return list;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    public string? Canonical(string path)
    {
        var buffer = stackalloc byte[1025];
        return realpath(path, buffer) == 0 ? null : Marshal.PtrToStringUTF8((nint)buffer);
    }

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)] private static partial int lstat(string path, byte* info);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)] private static partial nint realpath(string path, byte* buffer);
}
#endif
