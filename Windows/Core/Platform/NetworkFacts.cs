using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace AbuCleaner.Core;

/// <summary>Was Windows selbst über die Verbindung weiß. Fragt nie nach dem Namen des WLANs, dafür bräuchte es die Standortfreigabe.</summary>
public static unsafe partial class NetworkFacts
{
    /// <summary>Im Zweifel ja: Ob es wirklich ins Internet geht, zeigt erst der Test.</summary>
    public static bool IsOnline()
    {
        if (!OperatingSystem.IsWindows()) return true;
        short connected = 0; var manager = Make(new Guid("dcb00000-570f-4a9b-8d69-199fdba5723b"));
        if (manager == 0) return NetworkInterface.GetIsNetworkAvailable();
        // INetworkListManager::get_IsConnected
        try { return ((delegate* unmanaged[Stdcall]<nint, short*, int>)Slot(manager, 12))(manager, &connected) != 0 || connected != 0; } finally { Marshal.Release(manager); }
    }

    /// <summary>Hotspot, Mobilfunk oder als „getaktet“ eingestellt.</summary>
    public static bool IsCostly()
    {
        if (!OperatingSystem.IsWindows() || Make(new Guid("dcb00008-570f-4a9b-8d69-199fdba5723b")) is not (not 0 and var manager)) return false;
        uint cost = 0;
        // INetworkCostManager::GetCost
        try { return ((delegate* unmanaged[Stdcall]<nint, uint*, void*, int>)Slot(manager, 3))(manager, &cost, null) == 0 && IsCostly(cost); } finally { Marshal.Release(manager); }
    }
    /// <summary>2: festes Volumen, 4: nach Verbrauch, 0x10000: Volumen aufgebraucht, 0x40000: Roaming.</summary>
    internal static bool IsCostly(uint cost) => (cost & (2 | 4 | 0x1_0000 | 0x4_0000)) != 0;

    /// <summary>Anschluss, über den die Verbindung zum Testserver wirklich lief.</summary>
    public static (NetworkLink Link, int? Signal) Link(IPAddress? own)
    {
        if (!OperatingSystem.IsWindows()) return (NetworkLink.Cable, null);
        var signals = Signals();
        if (own is { IsIPv4MappedToIPv6: true }) own = own.MapToIPv4();
        NetworkInterface? used = null;
        try { used = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(one => own is not null && one.GetIPProperties().UnicastAddresses.Any(address => address.Address.Equals(own))); } catch (NetworkInformationException) { }
        return used?.NetworkInterfaceType switch
        {
            NetworkInterfaceType.Wireless80211 => (NetworkLink.Wireless, Guid.TryParse(used.Id, out var id) && signals.TryGetValue(id, out var signal) ? signal : null),
            NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => (NetworkLink.Mobile, null),
            NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet when !IsVirtual(used) => (NetworkLink.Cable, null),
            // Ein VPN läuft über einen echten Anschluss darunter.
            _ => signals.Count > 0 ? (NetworkLink.Wireless, signals.Values.First()) : (NetworkLink.Cable, null),
        };
    }
    private static bool IsVirtual(NetworkInterface link) => Guid.TryParse(link.Id, out var id) && !SystemReader.RealLinks().Contains(id);

    /// <summary>Empfang aller verbundenen WLAN-Anschlüsse in dBm.</summary>
    private static Dictionary<Guid, int?> Signals()
    {
        var found = new Dictionary<Guid, int?>(); nint client = 0; byte* list = null;
        try
        {
            if (WlanOpenHandle(2, 0, out _, out client) != 0 || WlanEnumInterfaces(client, 0, out list) != 0) return found;
            for (var index = 0; index < *(int*)list; index++)
            {
                // Je Anschluss: Kennung, 256 Zeichen Name, Zustand. 1 heißt verbunden.
                var link = list + 8 + index * 532; var id = *(Guid*)link;
                if (*(int*)(link + 528) != 1) continue;
                int? strength = null;
                if (WlanQueryInterface(client, id, 0x1000_0102, 0, out var size, out var value, 0) == 0) { if (size >= 4 && *(int*)value is < 0 and > -127 and var level) strength = level; WlanFreeMemory(value); }
                found[id] = strength;
            }
        }
        // Windows ohne WLAN-Dienst, etwa manche Server
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { }
        finally { if (list != null) WlanFreeMemory(list); if (client != 0) WlanCloseHandle(client, 0); }
        return found;
    }

    /// <summary>Die Netzwerkliste von Windows in der gewünschten Schnittstelle, sonst 0.</summary>
    private static nint Make(Guid kind)
    {
        CoInitializeEx(0, 0);
        return CoCreateInstance(new Guid("dcb00c01-570f-4a9b-8d69-199fdba5723b"), 0, 0x17, kind, out var manager) < 0 ? 0 : manager;
    }
    private static nint Slot(nint thing, int index) => (*(nint**)thing)[index];

    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint model);
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid wanted, out nint result);
    [LibraryImport("wlanapi.dll")] private static partial uint WlanOpenHandle(uint version, nint reserved, out uint used, out nint client);
    [LibraryImport("wlanapi.dll")] private static partial uint WlanCloseHandle(nint client, nint reserved);
    [LibraryImport("wlanapi.dll")] private static partial uint WlanEnumInterfaces(nint client, nint reserved, out byte* list);
    [LibraryImport("wlanapi.dll")] private static partial uint WlanQueryInterface(nint client, in Guid link, uint what, nint reserved, out uint size, out byte* value, nint kind);
    [LibraryImport("wlanapi.dll")] private static partial void WlanFreeMemory(void* memory);
}
