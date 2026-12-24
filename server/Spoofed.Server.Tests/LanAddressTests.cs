using System.Net.NetworkInformation;
using Spoofed.Server.Network;

namespace Spoofed.Server.Tests;

public class LanAddressTests
{
    private static AdapterAddress Wsl(string ip = "172.21.208.1") =>
        new(ip, "vEthernet (WSL (Hyper-V firewall))", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet, HasGateway: false);

    private static AdapterAddress WiFi(string ip = "192.168.1.144") =>
        new(ip, "Wi-Fi", "Intel(R) Wi-Fi 6 AX201 160MHz", NetworkInterfaceType.Wireless80211, HasGateway: true);

    [Fact]
    public void Rank_PutsRealWiFiAheadOfWslAdapterListedFirst()
    {
        var ranked = LanAddresses.Rank([Wsl(), WiFi()]);
        Assert.Equal(["192.168.1.144", "172.21.208.1"], ranked);
    }

    [Fact]
    public void Rank_PrefersAdapterWithGateway()
    {
        var noGateway = new AdapterAddress("10.0.0.5", "Ethernet 2", "Realtek USB GbE", NetworkInterfaceType.Ethernet, HasGateway: false);
        var ranked = LanAddresses.Rank([noGateway, WiFi()]);
        Assert.Equal("192.168.1.144", ranked[0]);
    }

    [Fact]
    public void Rank_KeepsVirtualAddressWhenItIsTheOnlyOne() =>
        Assert.Equal(["172.21.208.1"], LanAddresses.Rank([Wsl()]));

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.10.20")]
    [InlineData("fe80::1")]
    public void Rank_DropsLoopbackLinkLocalAndIPv6(string ip) =>
        Assert.Empty(LanAddresses.Rank([WiFi(ip)]));

    [Theory]
    [InlineData("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter")]
    [InlineData("Ethernet 3", "VirtualBox Host-Only Ethernet Adapter")]
    [InlineData("VMware Network Adapter VMnet8", "VMware Virtual Ethernet Adapter for VMnet8")]
    [InlineData("docker0", "docker0")]
    public void IsVirtual_RecognizesCommonVirtualAdapters(string name, string description) =>
        Assert.True(LanAddresses.IsVirtual(new AdapterAddress("10.1.1.1", name, description, NetworkInterfaceType.Ethernet, false)));

    [Fact]
    public void IsVirtual_DoesNotFlagRealWiFi() =>
        Assert.False(LanAddresses.IsVirtual(WiFi()));
}
