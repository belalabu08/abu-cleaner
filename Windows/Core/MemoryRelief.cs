namespace AbuCleaner.Core;

/// <summary>Ergebnis einer RAM-Bereinigung: zwei Messungen, nichts Geschätztes.</summary>
/// <param name="WasUnderPressure">Der Speicher war schon vorher knapp. Dann hilft nur, Programme zu beenden.</param>
public sealed record MemoryReport(long Before, long After, bool WasUnderPressure = false)
{
    public long Freed => Math.Max(0, Before - After);
    /// <summary>Kleinere Unterschiede entstehen auch von allein.</summary>
    public bool IsNoticeable => Freed >= 100_000_000;
}

/// <summary>
/// Bittet Windows, Programmen den gerade unbenutzten Speicher abzunehmen. Kein Programm wird beendet, keine Datei gelöscht.
/// Was ein Programm wirklich braucht, holt es sich sofort zurück. Deshalb wird erst nach einer Pause gemessen.
/// </summary>
public sealed class MemoryRelief
{
    public TimeSpan Settle { get; init; } = TimeSpan.FromSeconds(4);
    /// <summary>Ab hier müsste Windows auf das Laufwerk auslagern, das wäre langsamer als vorher.</summary>
    public double PressureShare { get; init; } = 0.92;
    public Func<MemoryReading?> Read { get; init; } = SystemReader.Memory;
    public Action<CancellationToken> Trim { get; init; } = cancel => SystemReader.TrimAll(cancel);

    public MemoryReport? Run(CancellationToken cancel = default)
    {
        if (Read() is not { } before) return null;
        if (before.Share >= PressureShare) return new(before.Used, before.Used, true);
        Trim(cancel);
        if (cancel.WaitHandle.WaitOne(Settle)) cancel.ThrowIfCancellationRequested();
        return Read() is { } after ? new(before.Used, after.Used) : null;
    }
}
