using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AbuCleaner.App;

/// <summary>Etwas, dessen Änderung Teile der Oberfläche neu aufbaut.</summary>
public abstract class Signal
{
    private readonly HashSet<Live> readers = [];
    public event Action? Changed;
    protected void Read() { if (Live.Current is { } live && readers.Add(live)) live.Sources.Add(this); }
    protected void Raise()
    {
        foreach (var live in readers.ToArray()) live.Refresh();
        Changed?.Invoke();
    }
    internal void Forget(Live live) => readers.Remove(live);
}

/// <summary>Ein Wert, den die Oberfläche beobachtet. Lesen in einer <see cref="Live"/> meldet sie an.</summary>
public sealed class State<T>(T start) : Signal
{
    private T value = start;
    public T Value
    {
        get { Read(); return value; }
        set { if (EqualityComparer<T>.Default.Equals(this.value, value)) return; this.value = value; Raise(); }
    }
    /// <summary>Lesen, ohne bei Änderungen neu zu bauen.</summary>
    public T Peek => value;
    /// <summary>Der Inhalt hat sich geändert, das Objekt ist dasselbe geblieben.</summary>
    public void Touch() => Raise();
}

/// <summary>Auswahl von Dateien. Zeilen hören auf <see cref="Signal.Changed"/>, statt die ganze Liste neu zu bauen.</summary>
public sealed class Picks : Signal
{
    private readonly HashSet<string> paths = new(Core.Fs.PathComparer);
    public IReadOnlySet<string> All { get { Read(); return paths; } }
    public IReadOnlySet<string> Peek => paths;
    public bool Has(string path) => paths.Contains(path);
    public void Set(string path, bool on) { if (on ? paths.Add(path) : paths.Remove(path)) Raise(); }
    public void Add(IEnumerable<string> more) { var before = paths.Count; paths.UnionWith(more); if (paths.Count != before) Raise(); }
    public void Remove(IEnumerable<string> gone) { var before = paths.Count; paths.ExceptWith(gone); if (paths.Count != before) Raise(); }
    public void Replace(IEnumerable<string> with) { var next = with.ToList(); if (paths.Count == next.Count && next.All(paths.Contains)) return; paths.Clear(); paths.UnionWith(next); Raise(); }
    public void Clear() => Replace([]);
}

/// <summary>
/// Ein Stück Oberfläche, das sich neu aufbaut, sobald sich etwas ändert, das beim Aufbau gelesen wurde.
/// Neues steigt nur ein, wenn <paramref name="key"/> wechselt. Sonst würde jede Zahl die ganze Seite bewegen.
/// </summary>
public sealed class Live(Func<Control?> build, Func<object?>? key = null, Point? enter = null) : Decorator
{
    internal static Live? Current { get; private set; }
    internal readonly List<Signal> Sources = [];
    private object? last;
    private bool isFirst = true, isPending, isHere;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); isHere = true; Rebuild(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); isHere = false; Release(); }
    private void Release() { foreach (var source in Sources) source.Forget(this); Sources.Clear(); }

    internal void Refresh()
    {
        if (isPending || !isHere) return;
        isPending = true;
        Dispatcher.UIThread.Post(() => { if (isPending && isHere) Rebuild(); isPending = false; }, DispatcherPriority.Render);
    }

    private void Rebuild()
    {
        isPending = false;
        Release();
        Live? outer = Current; var arriving = Motion.Arriving;
        try
        {
            Current = this;
            var now = key?.Invoke();
            var isNew = isFirst || !Equals(now, last);
            // Beim ersten Aufbau entscheidet die umgebende Fläche, ob etwas einsteigt.
            Motion.Arriving = isFirst ? arriving : isNew;
            var next = build();
            Current = null;
            Child = next;
            if (!isFirst && isNew && enter is { } from && next is not null) Motion.Enter(next, from);
            last = now; isFirst = false;
        }
        finally { Current = outer; Motion.Arriving = arriving; }
    }
}
