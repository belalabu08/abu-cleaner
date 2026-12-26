using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AbuCleaner.Core;

/// <summary>Dateisystem über die dokumentierten Windows-Aufrufe. Ein Ordner braucht nur einen Zugriff für alle Einträge.</summary>
public sealed unsafe partial class WindowsFileSystem : IFileSystem
{
    private const uint ReadAttributes = 0x80, ListDirectory = 0x1, ShareAll = 7, OpenExisting = 3;
    private const uint BackupSemantics = 0x0200_0000, OpenReparsePoint = 0x0020_0000, OpenNoRecall = 0x0010_0000;
    private const uint Hidden = 0x2, SystemFlag = 0x4, Directory = 0x10, Reparse = 0x400, Offline = 0x1000, RecallOnOpen = 0x4_0000, RecallOnData = 0x40_0000;

    public FileFacts? Stat(string path)
    {
        using var handle = Open(path, ReadAttributes, BackupSemantics | OpenReparsePoint | OpenNoRecall);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info)) return null;
        uint tag = 0;
        if ((info.Attributes & Reparse) != 0)
        {
            AttributeTag found;
            if (GetFileInformationByHandleEx(handle, 9, &found, (uint)sizeof(AttributeTag))) tag = found.Tag;
        }
        long size = (long)info.SizeHigh << 32 | info.SizeLow, allocated = size;
        Standard standard;
        if (GetFileInformationByHandleEx(handle, 1, &standard, (uint)sizeof(Standard))) allocated = standard.Allocation;
        return Facts(info.Volume, (ulong)info.IndexHigh << 32 | info.IndexLow, info.Attributes, tag, size, allocated, (long)info.WriteHigh << 32 | info.WriteLow);
    }

    public List<(string, FileFacts)>? List(string folder)
    {
        using var handle = Open(folder, ListDirectory, BackupSemantics | OpenNoRecall);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var self) || (self.Attributes & Directory) == 0) return null;
        var entries = new List<(string, FileFacts)>();
        const int length = 64 * 1024;
        var buffer = (byte*)NativeMemory.AlignedAlloc(length, 8);
        try
        {
            // 11 beginnt von vorn, 10 liest weiter (FileIdBothDirectoryInfo).
            for (var kind = 11; GetFileInformationByHandleEx(handle, kind, buffer, length); kind = 10)
            {
                var entry = buffer;
                while (true)
                {
                    var name = new string((char*)(entry + 104), 0, *(int*)(entry + 60) / 2);
                    if (name is not ("." or ".."))
                    {
                        var attributes = *(uint*)(entry + 56);
                        // Bei Abzweigungen steht hier statt der Größe erweiterter Attribute die Art der Abzweigung.
                        var tag = (attributes & Reparse) != 0 ? *(uint*)(entry + 64) : 0;
                        entries.Add((name, Facts(self.Volume, *(ulong*)(entry + 96), attributes, tag, *(long*)(entry + 40), *(long*)(entry + 48), *(long*)(entry + 24))));
                    }
                    var next = *(uint*)entry;
                    if (next == 0) break;
                    entry += next;
                }
            }
            // 18: keine weiteren Einträge. 2: leeres Laufwerk.
            return Marshal.GetLastPInvokeError() is 18 or 2 ? entries : null;
        }
        finally { NativeMemory.AlignedFree(buffer); }
    }

    private static FileFacts Facts(uint volume, ulong index, uint attributes, uint tag, long size, long allocated, long modified)
    {
        var folder = (attributes & Directory) != 0;
        // Nur Verweise auf andere Orte sind Links. OneDrive und komprimierte Dateien nutzen denselben Mechanismus, sind aber gewöhnliche Dateien.
        var isLink = (attributes & Reparse) != 0 && (tag & 0x2000_0000) != 0;
        return new(volume, index, folder, isLink, !folder && (attributes & (Offline | RecallOnOpen | RecallOnData)) != 0 || folder && (attributes & RecallOnOpen) != 0,
            (attributes & Hidden) != 0, (attributes & SystemFlag) != 0, folder ? 0 : size, folder ? 0 : allocated, modified);
    }

    public string? Canonical(string path)
    {
        using var handle = Open(path, 0, BackupSemantics | OpenNoRecall);
        if (handle.IsInvalid) return null;
        var buffer = new char[1024];
        while (true)
        {
            uint length;
            fixed (char* start = buffer) length = GetFinalPathNameByHandle(handle, start, (uint)buffer.Length, 0);
            // Manche Laufwerke (RAM-Disk, Netz) kennen keinen eindeutigen Pfad.
            if (length == 0) return Path.GetFullPath(path);
            if (length < buffer.Length) return Plain(new string(buffer, 0, (int)length));
            buffer = new char[length + 1];
        }
    }

    private static string Plain(string path) =>
        path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + path[8..] : path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;

    /// <summary>Schreibweise ohne Längengrenze.</summary>
    public static string Long(string path)
    {
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
        path = Path.GetFullPath(path);
        return path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
    }

    private static SafeFileHandle Open(string path, uint access, uint flags) => CreateFile(Long(path), access, ShareAll, 0, OpenExisting, flags, 0);

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandle
    {
        public uint Attributes, CreateLow, CreateHigh, AccessLow, AccessHigh, WriteLow, WriteHigh, Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [StructLayout(LayoutKind.Sequential)] private struct AttributeTag { public uint Attributes, Tag; }
    [StructLayout(LayoutKind.Sequential)] private struct Standard { public long Allocation, End; public uint Links; public byte DeletePending, IsDirectory; }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [LibraryImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandle info);
    [LibraryImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle handle, int kind, void* buffer, uint length);
    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle handle, char* path, uint length, uint flags);
}
