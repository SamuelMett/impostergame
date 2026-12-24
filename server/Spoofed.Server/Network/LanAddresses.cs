using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Spoofed.Server.Network;

/// <summary>One IPv4 address on one network adapter, with what's needed to rank it.</summary>
public sealed record AdapterAddress(
    string Address,
    string AdapterName,
    string AdapterDescription,
    NetworkInterfaceType Type,
    bool HasGateway);

/// <summary>
/// Finds the addresses students can reach this machine at, best first.
/// The first one is what the host screen shows as the join address.
/// </summary>
public static class LanAddresses
{
    // Adapters that exist on the machine but that other devices on the classroom network
    // can't reach: WSL / Hyper-V switches, Docker, VM software and similar.
    private static readonly string[] VirtualMarkers =
    [
        "vEthernet", "Hyper-V", "WSL", "Docker", "VirtualBox", "VMware", "Virtual", "vmnet", "veth", "br-",
    ];

    public static IReadOnlyList<string> Find() => Rank(Collect());

    /// <summary>
    /// Orders candidates so a real Wi-Fi or Ethernet adapter with a default gateway comes first and
    /// virtual adapters come last. Nothing is dropped except link-local and loopback addresses, so a
    /// machine with only unusual adapters still shows something.
    /// </summary>
    public static IReadOnlyList<string> Rank(IEnumerable<AdapterAddress> candidates) =>
        candidates
            .Where(c => IPAddress.TryParse(c.Address, out var ip)
                        && ip.AddressFamily == AddressFamily.InterNetwork
                        && !IPAddress.IsLoopback(ip)
                        && !c.Address.StartsWith("169.254.", StringComparison.Ordinal))
            .Select((c, index) => (c, index))
            .OrderBy(x => IsVirtual(x.c) ? 1 : 0)
            .ThenBy(x => x.c.HasGateway ? 0 : 1)
            .ThenBy(x => x.c.Type is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet ? 0 : 1)
            .ThenBy(x => x.index)
            .Select(x => x.c.Address)
            .Distinct()
            .ToList();

    public static bool IsVirtual(AdapterAddress c) =>
        VirtualMarkers.Any(m =>
            c.AdapterName.Contains(m, StringComparison.OrdinalIgnoreCase)
            || c.AdapterDescription.Contains(m, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<AdapterAddress> Collect()
    {
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            var props = n.GetIPProperties();
            var hasGateway = props.GatewayAddresses.Any(g =>
                g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));

            foreach (var a in props.UnicastAddresses)
                yield return new AdapterAddress(a.Address.ToString(), n.Name, n.Description, n.NetworkInterfaceType, hasGateway);
        }
    }
}
