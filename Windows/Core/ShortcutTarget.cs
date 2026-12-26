using System.Text;

namespace AbuCleaner.Core;

/// <summary>Liest das Ziel einer Verknüpfung (.lnk) nach der von Microsoft veröffentlichten Beschreibung MS-SHLLINK.</summary>
public static class ShortcutTarget
{
    public static string? Read(string path)
    {
        try
        {
            var data = File.ReadAllBytes(path);
            if (data.Length < 76 || BitConverter.ToInt32(data, 0) != 0x4C) return null;
            var flags = BitConverter.ToUInt32(data, 20);
            var position = 76;
            if ((flags & 1) != 0) position += 2 + BitConverter.ToUInt16(data, position);
            if ((flags & 2) == 0) return null;
            var info = position;
            int header = BitConverter.ToInt32(data, info + 4), kinds = BitConverter.ToInt32(data, info + 8);
            if ((kinds & 1) == 0) return null;
            if (header >= 0x24) return Wide(data, info + BitConverter.ToInt32(data, info + 28)) + Wide(data, info + BitConverter.ToInt32(data, info + 32));
            return Narrow(data, info + BitConverter.ToInt32(data, info + 16)) + Narrow(data, info + BitConverter.ToInt32(data, info + 24));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException) { return null; }
    }

    private static string Wide(byte[] data, int start)
    {
        var end = start;
        while (end + 1 < data.Length && (data[end] | data[end + 1]) != 0) end += 2;
        return Encoding.Unicode.GetString(data, start, end - start);
    }
    private static string Narrow(byte[] data, int start)
    {
        var end = Array.IndexOf(data, (byte)0, start);
        return Encoding.Latin1.GetString(data, start, (end < 0 ? data.Length : end) - start);
    }

    /// <summary>Schreibt eine einfache Verknüpfung, nur für Demo und Tests.</summary>
    public static void Write(string path, string target)
    {
        using var file = new BinaryWriter(File.Create(path));
        file.Write(0x4C); file.Write(new Guid("00021401-0000-0000-C000-000000000046").ToByteArray());
        file.Write(0x82u); // LinkInfo, Unicode
        file.Write(new byte[76 - 24]);
        byte[] narrow = [.. Encoding.Latin1.GetBytes(target), 0], wide = [.. Encoding.Unicode.GetBytes(target), 0, 0];
        const int header = 0x24, volume = 17;
        int local = header + volume, tail = local + narrow.Length, wideStart = tail + 1, wideTail = wideStart + wide.Length, size = wideTail + 2;
        foreach (var number in new[] { size, header, 1, header, local, 0, tail, wideStart, wideTail }) file.Write(number);
        foreach (var number in new[] { volume, 3, 0, 16 }) file.Write(number);
        file.Write((byte)0); file.Write(narrow); file.Write((byte)0); file.Write(wide); file.Write((short)0); file.Write(0);
    }
}
