using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PowerBGInfo;

/// <summary>Details of the adapter whose address the IPv4Address value shows: the first active one, preferring a default gateway.</summary>
internal sealed class PrimaryNetworkAdapter {
    public string Name { get; private set; } = SystemInfoProvider.Unknown;
    public string Type { get; private set; } = SystemInfoProvider.Unknown;
    public string MacAddress { get; private set; } = SystemInfoProvider.Unknown;
    public string Gateway { get; private set; } = SystemInfoProvider.Unknown;
    public string DnsServers { get; private set; } = SystemInfoProvider.Unknown;
    public bool WasRead { get; private set; }

    /// <summary>Reads the adapter. Portable platforms look for an IPv4 address across all adapters first, so the details must do the same.</summary>
    public static PrimaryNetworkAdapter Read(bool preferIPv4 = false) {
        try {
            var adapters = NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .OrderByDescending(adapter => preferIPv4 && HasIPv4(adapter))
                .ThenByDescending(HasGateway);
            foreach (var adapter in adapters) {
                try {
                    var properties = adapter.GetIPProperties();
                    if (!properties.UnicastAddresses.Any(value => IsShown(value.Address))) continue;
                    var gateways = ReadList(() => properties.GatewayAddresses.Select(value => value.Address));
                    var dnsServers = ReadList(() => properties.DnsAddresses);
                    return new PrimaryNetworkAdapter {
                        Name = SystemInfoProvider.OrUnknown(adapter.Name),
                        Type = DescribeType(adapter.NetworkInterfaceType),
                        MacAddress = SystemInfoProvider.OrUnknown(FormatMac(adapter.GetPhysicalAddress().GetAddressBytes())),
                        Gateway = SystemInfoProvider.OrUnknown(Join(gateways)),
                        DnsServers = SystemInfoProvider.OrUnknown(Join(dnsServers)),
                        WasRead = gateways != null && dnsServers != null
                    };
                } catch { /* One unavailable adapter does not hide the others. */ }
            }
        } catch { /* Network facts are optional. */ }
        return new PrimaryNetworkAdapter();
    }

    internal static string DescribeType(NetworkInterfaceType type) => type switch {
        NetworkInterfaceType.Ethernet or NetworkInterfaceType.Ethernet3Megabit or NetworkInterfaceType.FastEthernetT
            or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.GigabitEthernet => "Wired",
        NetworkInterfaceType.Wireless80211 => "Wi-Fi",
        NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => "Mobile",
        NetworkInterfaceType.Ppp or NetworkInterfaceType.Tunnel => "VPN",
        _ => SystemInfoProvider.Unknown
    };

    // macOS reports 02-00-00-00-00-00 to programs that may not see the real address.
    internal static string FormatMac(byte[] address) =>
        address.All(value => value == 0) || (address[0] == 2 && address.Skip(1).All(value => value == 0)) ? string.Empty : string.Join("-", address.Select(value => value.ToString("X2")));

    // IPv4 is what people read out to a service desk; IPv6 shows only when it is all there is.
    private static string Join(IPAddress[]? addresses) {
        var usable = (addresses ?? Array.Empty<IPAddress>()).Where(value => !value.Equals(IPAddress.Any) && !value.Equals(IPAddress.IPv6Any) && !value.IsIPv6SiteLocal).ToArray();
        var ipv4 = usable.Where(value => value.AddressFamily == AddressFamily.InterNetwork).ToArray();
        return string.Join(" / ", (ipv4.Length > 0 ? ipv4 : usable).Select(value => value.ToString()).Distinct());
    }

    // macOS and some Linux adapters do not support every list; the rest of the details stay usable.
    private static IPAddress[]? ReadList(Func<IEnumerable<IPAddress>> read) {
        try { return read().ToArray(); }
        catch { return null; }
    }

    private static bool IsShown(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetwork || (address.AddressFamily == AddressFamily.InterNetworkV6 && !address.IsIPv6LinkLocal);

    private static bool HasIPv4(NetworkInterface adapter) {
        try { return adapter.GetIPProperties().UnicastAddresses.Any(value => value.Address.AddressFamily == AddressFamily.InterNetwork); }
        catch { return false; }
    }

    private static bool HasGateway(NetworkInterface adapter) {
        try { return adapter.GetIPProperties().GatewayAddresses.Count > 0; }
        catch { return false; }
    }
}
