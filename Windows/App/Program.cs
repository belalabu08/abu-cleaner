using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using AbuCleaner.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace AbuCleaner.App;

public static partial class Program
{
    private const string Name = "AbuCleaner.Fenster";

    [STAThread]
    public static int Main(string[] args)
    {
        // Es läuft immer nur eine App. Ein zweiter Start reicht seinen Auftrag weiter. Probeläufe zählen nicht mit.
        var isDemo = args.Contains("--demo"); Mutex? only = null;
        if (!isDemo) { only = new Mutex(true, $@"Local\{Name}", out var isFirst); if (!isFirst) { Forward(args); return 0; } }
        AppBuilder.Configure<Application>().UsePlatformDetect().With(Drawing(args)).Start((app, _) => Run(app, args, isDemo), args);
        SystemBridge.RemoveTray(); GC.KeepAlive(only);
        return 0;
    }

    /// <summary>Bleibt das Fenster leer, liegt es meist am Grafiktreiber. <c>--grafik software</c> zeichnet dann ohne Grafikchip, <c>--grafik opengl</c> auf anderem Weg.</summary>
    private static Win32PlatformOptions Drawing(string[] args) => Places.Argument(args, "--grafik") switch
    {
        "software" => new() { RenderingMode = [Win32RenderingMode.Software] },
        "opengl" => new() { RenderingMode = [Win32RenderingMode.Wgl, Win32RenderingMode.Software] },
        _ => new(),
    };

    /// <summary>Gemeinsam mit den Prüfbildern: Farben und Grundstil.</summary>
    internal static AppModel Prepare(Application app, string[] args)
    {
        app.Styles.Add(new FluentTheme()); Tone.Install(app);
        var model = new AppModel(args); model.Settings.Apply();
        return model;
    }

    private static void Run(Application app, string[] args, bool isDemo)
    {
        var model = Prepare(app, args); var window = new MainWindow(); SystemBridge.Window = window;
        void Front() { if (!window.IsVisible) window.Show(); if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal; window.Activate(); }
        void Follow(string[] orders)
        {
            Front();
            if (Places.Argument(orders, "--ansehen") is { } path) { model.Inspect([path]); return; }
            if (orders.Select(Shortcuts.Parse).FirstOrDefault(name => name is not null) is { } name) { model.Settings.IntroDone.Value = true; Shortcuts.Run(name, model); }
        }
        TrayPanel? panel = null;
        void Quit() { window.IsLeaving = true; if (!window.IsVisible) window.Show(); window.Close(); }
        SystemBridge.TrayClicked += () => (panel ??= new((page, prepare) => { model.Settings.IntroDone.Value = true; prepare(); model.Open(page); Front(); }, Quit)).Toggle(SystemBridge.TrayPlace());
        SystemBridge.NoticeClicked += () => { model.Open(Page.Overview); Front(); };
        model.Settings.ShowsTray.Changed += () => SystemBridge.ShowTray(model.Settings.ShowsTray.Peek);
        model.Analyzed += () => { if (model.Settings.Notifies.Peek && !window.IsActive) SystemBridge.Notify(L("Scan complete", "Untersuchung fertig"), Summary(model)); };
        window.Opened += (_, _) => { SystemBridge.ShowTray(model.Settings.ShowsTray.Peek); if (args.Length > 0) Follow(args); };
        window.Closed += (_, _) => panel?.Close();
        if (!isDemo) { SystemBridge.SpeakInExplorer(); model.Settings.Language.Changed += SystemBridge.SpeakInExplorer; }
        if (!isDemo) Listen(orders => Dispatcher.UIThread.Post(() => Follow(orders)));
        window.Show(); app.Run(window);
    }

    private static string Summary(AppModel model)
    {
        var free = model.Volume.Peek is { } volume ? L($"{volume.Available.Size()} free.", $"{volume.Available.Size()} frei.") : ""; var found = model.Suggestions.Sum(suggestion => suggestion.Bytes);
        return found > 0 ? L($"{free} You could clean up {found.Size()}.", $"{free} {found.Size()} könntest du aufräumen.").Trim() : L($"{free} All clean.", $"{free} Alles sauber.").Trim();
    }

    // Aufträge gehen nur zwischen Programmen desselben Benutzers hin und her

    private static void Forward(string[] args)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(3000);
            if (OperatingSystem.IsWindows()) AllowSetForegroundWindow(-1);
            pipe.Write(Encoding.UTF8.GetBytes(string.Join('\0', args)));
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException) { }
    }
    private static string Pipe => $"{Name}.{Environment.UserName}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    private static void Listen(Action<string[]> received) => _ = Task.Run(async () =>
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(Pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync();
                using var limit = new CancellationTokenSource(3000); var bytes = new byte[32 << 10]; var count = await pipe.ReadAtLeastAsync(bytes, bytes.Length, false, limit.Token);
                received(Encoding.UTF8.GetString(bytes, 0, count).Split('\0', StringSplitOptions.RemoveEmptyEntries));
            }
            catch (Exception) { await Task.Delay(1000); }
        }
    });

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool AllowSetForegroundWindow(int process);
}
