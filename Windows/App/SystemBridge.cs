using System.Diagnostics;
using System.Runtime.InteropServices;
using AbuCleaner.Core;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;

namespace AbuCleaner.App;

/// <summary>Adressen wie <c>abucleaner://untersuchen</c> für Verknüpfungen. Sie öffnen Bereiche oder starten eine Suche. Entfernen lässt sich darüber nichts.</summary>
public static class Shortcuts
{
    public static readonly string[] All = ["uebersicht", "untersuchen", "speicher", "grosse", "aufraeumen", "doppeltes", "fotos", "programme", "autostart", "papierkorb", "verlauf"];
    public static string? Parse(string argument) => argument.StartsWith("abucleaner:", StringComparison.OrdinalIgnoreCase) ? argument[11..].Trim('/').ToLowerInvariant() is var name && All.Contains(name) ? name : "uebersicht" : null;
    public static void Run(string name, AppModel model)
    {
        switch (name)
        {
            case "untersuchen": model.Open(Page.Overview); model.Analyze(); break;
            case "speicher": model.StorageTab.Value = StorageTab.Folders; model.Open(Page.Storage); break;
            case "grosse": model.StorageTab.Value = StorageTab.Large; model.Open(Page.Storage); break;
            case "aufraeumen": model.Open(model.Settings.SimpleMode.Peek ? Page.Guide : Page.Cleanup); break;
            case "doppeltes": model.DuplicateTab.Value = DuplicateTab.Exact; model.Open(Page.Duplicates); break;
            case "fotos": model.DuplicateTab.Value = DuplicateTab.Photos; model.Open(Page.Duplicates); break;
            case "programme": model.AppsTab.Value = AppsTab.Installed; model.Open(Page.Apps); break;
            case "autostart": model.AppsTab.Value = AppsTab.Startup; model.Open(Page.Apps); break;
            case "papierkorb": model.Open(Page.Care); break;
            case "verlauf": model.HistoryTab.Value = HistoryTab.Cleaned; model.Open(Page.History); break;
            default: model.Open(Page.Overview); break;
        }
    }
}

/// <summary>Alles, was Windows für die Oberfläche erledigt: Explorer, Symbole, Mitteilungen, Einstellungen.</summary>
public static partial class SystemBridge
{
    public static Window? Window;

    // Explorer. Geöffnet wird immer nur ein Ordner, nie die Datei selbst.

    public static void Reveal(string path) => Explorer($"/select,\"{path}\"");
    public static void OpenFolder(string folder) { if (Fs.IsFolder(folder)) Explorer($"\"{folder}\""); }
    public static void OpenTrash(Places places) { if (places.DemoBin is { } bin) OpenFolder(bin); else Explorer("shell:RecycleBinFolder"); }
    private static void Explorer(string arguments)
    {
        if (!OperatingSystem.IsWindows()) return;
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), arguments) { UseShellExecute = false })?.Dispose(); } catch (Exception) { }
    }
    /// <summary>Seite der Windows-Einstellungen, etwa <c>ms-settings:appsfeatures</c>, oder ein Windows-Programm.</summary>
    public static void OpenThisPc() => Explorer("shell:MyComputerFolder");
    public static void OpenSettings(string address)
    {
        if (!OperatingSystem.IsWindows()) return;
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(); } catch (Exception) { }
    }

    /// <summary>Der Eintrag beim Rechtsklick im Explorer kommt vom Installer. Gibt es ihn, folgt sein Text der Sprache der App.</summary>
    public static void SpeakInExplorer()
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (var kind in new[] { "Directory", "*" })
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"Software\Classes\{kind}\shell\AbuCleaner", true); var text = L("Inspect with Abu Cleaner", "Mit Abu Cleaner ansehen");
                if (key is not null && key.GetValue("") as string != text) key.SetValue("", text);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
    }

    public static async Task<string?> PickFolder(string start)
    {
        if (Window?.StorageProvider is not { } provider) return null;
        var picked = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L("Look at this folder", "Diesen Ordner ansehen"), SuggestedStartLocation = await provider.TryGetFolderFromPathAsync(start) });
        return picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
    }

    // Symbole, wie sie auch der Explorer zeigt

    private static readonly Dictionary<string, Bitmap?> icons = new(StringComparer.OrdinalIgnoreCase);
    public static async Task<Bitmap?> IconOf(string path)
    {
        if (!OperatingSystem.IsWindows()) return null;
        // Gleiche Dateiarten haben dasselbe Symbol, nur Programme und Verknüpfungen bringen ein eigenes mit.
        var type = Path.GetExtension(path).ToLowerInvariant(); var isOwn = type is ".exe" or ".lnk" or ".ico" or ".msi" || Fs.IsFolder(path);
        var key = isOwn ? path : type;
        if (icons.TryGetValue(key, out var known)) return known;
        var icon = await Task.Run(() => Load(path));
        if (icons.Count > 600) icons.Clear();
        return icons[key] = icon;
    }

    private static readonly Lock shell = new();
    private static unsafe Bitmap? Load(string path)
    {
        // Die Shell verlangt je Faden eine Anmeldung und mag keine gleichzeitigen Anfragen.
        lock (shell)
        {
            var isReady = CoInitializeEx(0, 0) >= 0;
            try
            {
                FileInfoData info = default;
                if (SHGetFileInfo(path, 0, &info, (uint)sizeof(FileInfoData), 0x100) == 0 || info.Icon == 0) return null;
                try { return Picture(info.Icon); } finally { DestroyIcon(info.Icon); }
            }
            catch (Exception) { return null; }
            finally { if (isReady) CoUninitialize(); }
        }
    }
    private static unsafe Bitmap? Picture(nint icon)
    {
        const int size = 32;
        var header = new BitmapHeader { Size = 40, Width = size, Height = -size, Planes = 1, Bits = 32 };
        nint screen = CreateCompatibleDC(0), sheet = CreateDIBSection(screen, &header, 0, out var bits, 0, 0), before = SelectObject(screen, sheet);
        try
        {
            if (sheet == 0 || !DrawIconEx(screen, 0, 0, icon, size, size, 0, 0, 3)) return null;
            // Alte Symbole haben keine Deckkraft. Dann gilt alles Gezeichnete als deckend.
            var pixels = new Span<uint>((void*)bits, size * size); var hasAlpha = false;
            foreach (var pixel in pixels) if (pixel >> 24 != 0) { hasAlpha = true; break; }
            if (!hasAlpha) for (var index = 0; index < pixels.Length; index++) if (pixels[index] != 0) pixels[index] |= 0xFF000000;
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, bits, new(size, size), new(96, 96), size * 4);
        }
        finally { SelectObject(screen, before); DeleteObject(sheet); DeleteDC(screen); }
    }

    // Symbol im Infobereich. Es trägt auch die Mitteilungen.

    private const uint Callback = 0x8001, IconId = 1;
    private static uint taskbarCreated;
    private static nint trayIcon;
    private static bool isShown, isOnlyForNotice;
    /// <summary>Nur dann darf das Fenster verschwinden, ohne dass die App unauffindbar wird.</summary>
    public static bool IsInTray => isShown && !isOnlyForNotice;
    public static event Action? TrayClicked, NoticeClicked;

    public static void ShowTray(bool shows)
    {
        if (!OperatingSystem.IsWindows() || shows == (isShown && !isOnlyForNotice)) return;
        isOnlyForNotice = false;
        if (shows) AddTray(); else RemoveTray();
    }
    private static unsafe void AddTray()
    {
        if (Window is not { } window || window.TryGetPlatformHandle()?.Handle is not { } handle) return;
        if (taskbarCreated == 0) { taskbarCreated = RegisterWindowMessage("TaskbarCreated"); Win32Properties.AddWndProcHookCallback(window, Listen); }
        if (trayIcon == 0)
        {
            var size = Math.Clamp(GetSystemMetrics(49), 16, 64); var png = LightCore.Png(LightCore.Glyph(size));
            fixed (byte* data = png) trayIcon = CreateIconFromResourceEx(data, (uint)png.Length, 1, 0x30000, size, size, 0);
        }
        var note = Note(handle); note.Flags = 0x1 | 0x2 | 0x4 | 0x80; note.Icon = trayIcon;
        Put(note.Tip, 128, "Abu Cleaner");
        if (isShown) ShellNotifyIcon(1, &note); else isShown = ShellNotifyIcon(0, &note);
        note = Note(handle); note.Version = 3; ShellNotifyIcon(4, &note);
    }
    public static unsafe void RemoveTray()
    {
        if (!isShown || Window?.TryGetPlatformHandle()?.Handle is not { } handle) return;
        var note = Note(handle); ShellNotifyIcon(2, &note); isShown = false;
    }
    private static unsafe NotifyData Note(nint handle) => new() { Size = (uint)sizeof(NotifyData), Window = handle, Id = IconId, Callback = Callback };

    /// <summary>Ist das Symbol ausgeschaltet, erscheint es nur, solange die Mitteilung zu sehen ist.</summary>
    public static unsafe void Notify(string title, string text)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (!isShown) { AddTray(); isOnlyForNotice = true; }
        if (!isShown || Window?.TryGetPlatformHandle()?.Handle is not { } handle) return;
        var note = Note(handle); note.Flags = 0x10; note.InfoFlags = 0x4 | 0x80;
        Put(note.Info, 256, text); Put(note.InfoTitle, 64, title);
        ShellNotifyIcon(1, &note);
    }
    private static unsafe void Put(char* target, int length, string text) => text.AsSpan(0, Math.Min(text.Length, length - 1)).CopyTo(new Span<char>(target, length));

    private static nint Listen(nint window, uint message, nint wide, nint data, ref bool handled)
    {
        // Der Explorer ist neu gestartet und hat alle Symbole vergessen.
        if (message == taskbarCreated && isShown) { isShown = false; AddTray(); }
        if (message != Callback) return 0;
        handled = true;
        switch ((int)(data & 0xFFFF))
        {
            case 0x202 or 0x205 or 0x400 or 0x401: TrayClicked?.Invoke(); break;
            case 0x405: EndNotice(); NoticeClicked?.Invoke(); break;
            case 0x403 or 0x404: EndNotice(); break;
        }
        return 0;
    }
    private static void EndNotice() { if (isOnlyForNotice) { isOnlyForNotice = false; RemoveTray(); } }

    /// <summary>Wo das Symbol auf dem Bildschirm liegt. Steckt es im Überlauf, gilt der Mauszeiger.</summary>
    public static unsafe Avalonia.PixelPoint TrayPlace()
    {
        if (Window?.TryGetPlatformHandle()?.Handle is { } handle)
        {
            var which = new IconPlace { Size = (uint)sizeof(IconPlace), Window = handle, Id = IconId };
            if (ShellNotifyIconGetRect(&which, out var area) == 0) return new((area.Left + area.Right) / 2, (area.Top + area.Bottom) / 2);
        }
        GetCursorPos(out var at);
        return new(at.X, at.Y);
    }

    [StructLayout(LayoutKind.Sequential)] private struct IconPlace { public uint Size; public nint Window; public uint Id; public Guid Item; }
    [StructLayout(LayoutKind.Sequential)] private struct Area { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Spot { public int X, Y; }
    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconGetRect")] private static unsafe partial int ShellNotifyIconGetRect(IconPlace* which, out Area area);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetCursorPos(out Spot at);
    [LibraryImport("user32.dll")] private static partial int GetSystemMetrics(int index);
    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)] private static partial uint RegisterWindowMessage(string name);
    [LibraryImport("user32.dll")] private static unsafe partial nint CreateIconFromResourceEx(byte* data, uint size, int isIcon, uint version, int width, int height, uint flags);
    [StructLayout(LayoutKind.Sequential)] private unsafe struct FileInfoData { public nint Icon; public int Index; public uint Attributes; public fixed char Name[260]; public fixed char Type[80]; }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapHeader { public uint Size; public int Width, Height; public ushort Planes, Bits; public uint Compression, ImageSize; public int X, Y; public uint Used, Important, Extra; }
    [StructLayout(LayoutKind.Sequential)] private unsafe struct NotifyData
    {
        public uint Size; public nint Window; public uint Id, Flags, Callback; public nint Icon; public fixed char Tip[128]; public uint State, StateMask; public fixed char Info[256]; public uint Version;
        public fixed char InfoTitle[64]; public uint InfoFlags; public Guid Item; public nint BalloonIcon;
    }
    [LibraryImport("shell32.dll", EntryPoint = "SHGetFileInfoW", StringMarshalling = StringMarshalling.Utf16)] private static unsafe partial nint SHGetFileInfo(string path, uint attributes, FileInfoData* info, uint size, uint flags);
    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")] [return: MarshalAs(UnmanagedType.Bool)] private static unsafe partial bool ShellNotifyIcon(uint message, NotifyData* data);
    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint mode);
    [LibraryImport("ole32.dll")] private static partial void CoUninitialize();
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DestroyIcon(nint icon);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DrawIconEx(nint context, int x, int y, nint icon, int width, int height, uint step, nint brush, uint flags);
    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleDC(nint context);
    [LibraryImport("gdi32.dll")] private static unsafe partial nint CreateDIBSection(nint context, BitmapHeader* info, uint usage, out nint bits, nint section, uint offset);
    [LibraryImport("gdi32.dll")] private static partial nint SelectObject(nint context, nint thing);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DeleteObject(nint thing);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DeleteDC(nint context);
}
