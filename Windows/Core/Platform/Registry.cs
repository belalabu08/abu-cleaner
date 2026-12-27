using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace AbuCleaner.Core;

public enum Hive { User, Machine }
/// <summary>Ein Schlüssel der Registrierung. <c>Is32</c> meint den Bereich für 32-Bit-Programme.</summary>
public sealed record RegistryPlace(Hive Hive, string Key, bool Is32 = false)
{
    public RegistryPlace Sub(string name) => this with { Key = Key + "\\" + name };
    public override string ToString() => $"{(Hive == Hive.User ? "HKCU" : "HKLM")}\\{Key}";
}
/// <summary>Ein Wert, so wie er ist: Text, Zahl oder Bytes. Damit lässt er sich genau so zurückschreiben.</summary>
public sealed record RegistryData(string? Text = null, long? Number = null, byte[]? Bytes = null, bool Expands = false)
{
    public bool Equals(RegistryData? other) => other is not null && Text == other.Text && Number == other.Number && Expands == other.Expands
        && (Bytes ?? []).AsSpan().SequenceEqual(other.Bytes ?? []);
    public override int GetHashCode() => HashCode.Combine(Text, Number, Expands, Bytes?.Length);
}

public interface IRegistry
{
    IReadOnlyList<string> SubKeys(RegistryPlace place);
    /// <summary><c>null</c>, wenn es den Schlüssel nicht gibt.</summary>
    IReadOnlyDictionary<string, RegistryData>? Values(RegistryPlace place);
    void Set(RegistryPlace place, string name, RegistryData data);
    void Delete(RegistryPlace place, string name);
}

public sealed class WindowsRegistry : IRegistry
{
    private static RegistryKey? Open(RegistryPlace place, bool writable = false)
    {
        using var hive = RegistryKey.OpenBaseKey(place.Hive == Hive.User ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, place.Is32 ? RegistryView.Registry32 : RegistryView.Registry64);
        try { return hive.OpenSubKey(place.Key, writable); }
        catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    public IReadOnlyList<string> SubKeys(RegistryPlace place) { using var key = Open(place); return key?.GetSubKeyNames() ?? []; }

    public IReadOnlyDictionary<string, RegistryData>? Values(RegistryPlace place)
    {
        using var key = Open(place);
        if (key is null) return null;
        var values = new Dictionary<string, RegistryData>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in key.GetValueNames())
        {
            var expands = key.GetValueKind(name) == RegistryValueKind.ExpandString;
            var data = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) switch
            {
                string text => new RegistryData(Text: text, Expands: expands),
                int number => new RegistryData(Number: number),
                long number => new RegistryData(Number: number),
                byte[] bytes => new RegistryData(Bytes: bytes),
                _ => null,
            };
            if (data is not null) values[name] = data;
        }
        return values;
    }

    public void Set(RegistryPlace place, string name, RegistryData data)
    {
        if (place.Hive != Hive.User) throw new UnauthorizedAccessException();
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = hive.CreateSubKey(place.Key, true);
        if (data.Text is { } text) key.SetValue(name, text, data.Expands ? RegistryValueKind.ExpandString : RegistryValueKind.String);
        else if (data.Bytes is { } bytes) key.SetValue(name, bytes, RegistryValueKind.Binary);
        else key.SetValue(name, (int)(data.Number ?? 0), RegistryValueKind.DWord);
    }

    public void Delete(RegistryPlace place, string name)
    {
        if (place.Hive != Hive.User) throw new UnauthorizedAccessException();
        using var key = Open(place, true) ?? throw new ReportedException(P("The entry is no longer there.", "Der Eintrag ist nicht mehr da."));
        key.DeleteValue(name, true);
    }
}

public sealed record DemoValue(Hive Hive, string Key, bool Is32, string Name, RegistryData Data);
[JsonSerializable(typeof(List<DemoValue>))] internal sealed partial class DemoRegistryJson : JsonSerializerContext;

/// <summary>Registrierung der Demo und der Tests: eine gewöhnliche Datei, die echte bleibt unberührt.</summary>
public sealed class DemoRegistry : IRegistry
{
    private readonly string? file;
    private readonly Lock gate = new();
    public List<DemoValue> Entries { get; }

    public DemoRegistry(string? file = null)
    {
        this.file = file;
        Entries = file is not null && File.Exists(file) ? JsonSerializer.Deserialize(File.ReadAllText(file), DemoRegistryJson.Default.ListDemoValue) ?? [] : [];
    }

    private static bool Same(DemoValue value, RegistryPlace place) => value.Hive == place.Hive && value.Is32 == place.Is32 && value.Key.Equals(place.Key, StringComparison.OrdinalIgnoreCase);
    private void Save() { if (file is not null) File.WriteAllText(file, JsonSerializer.Serialize(Entries, DemoRegistryJson.Default.ListDemoValue)); }

    public IReadOnlyList<string> SubKeys(RegistryPlace place)
    {
        lock (gate) return Entries.Where(value => value.Hive == place.Hive && value.Is32 == place.Is32 && value.Key.StartsWith(place.Key + "\\", StringComparison.OrdinalIgnoreCase))
            .Select(value => value.Key[(place.Key.Length + 1)..].Split('\\')[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
    public IReadOnlyDictionary<string, RegistryData>? Values(RegistryPlace place)
    {
        lock (gate) { var found = Entries.Where(value => Same(value, place)).ToDictionary(value => value.Name, value => value.Data, StringComparer.OrdinalIgnoreCase); return found.Count > 0 ? found : null; }
    }
    public void Set(RegistryPlace place, string name, RegistryData data)
    {
        lock (gate) { Entries.RemoveAll(value => Same(value, place) && value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); Entries.Add(new(place.Hive, place.Key, place.Is32, name, data)); Save(); }
    }
    public void Delete(RegistryPlace place, string name)
    {
        lock (gate) { if (Entries.RemoveAll(value => Same(value, place) && value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) == 0) throw new ReportedException(P("The entry is no longer there.", "Der Eintrag ist nicht mehr da.")); Save(); }
    }
    public void DeleteKey(RegistryPlace place) { lock (gate) { Entries.RemoveAll(value => Same(value, place)); Save(); } }
}
