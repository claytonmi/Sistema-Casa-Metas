using System.Net;
using System.Net.NetworkInformation;
using Financas.Sync.Servidor;

namespace Financas.Sync.Tests;

public class EnderecoLocalTests
{
    private static InterfaceRede Rede(
        string ip, OperationalStatus status = OperationalStatus.Up,
        NetworkInterfaceType tipo = NetworkInterfaceType.Wireless80211, string descricao = "Intel Wi-Fi",
        bool gateway = true) =>
        new(descricao, status, tipo, [IPAddress.Parse(ip)], gateway);

    [Fact]
    public void Prefere_ipv4_privado_de_interface_ativa_e_real()
    {
        var escolhido = EnderecoLocal.Escolher(
        [
            Rede("127.0.0.1", tipo: NetworkInterfaceType.Loopback, descricao: "Loopback"),
            Rede("172.20.0.1", tipo: NetworkInterfaceType.Ethernet, descricao: "Hyper-V Virtual Ethernet Adapter", gateway: false),
            Rede("192.168.0.50", status: OperationalStatus.Down, tipo: NetworkInterfaceType.Ethernet, descricao: "Realtek"),
            Rede("192.168.1.10"),
        ]);

        Assert.Equal(IPAddress.Parse("192.168.1.10"), escolhido);
    }

    [Fact]
    public void Ignora_ipv6_e_link_local()
    {
        var escolhido = EnderecoLocal.Escolher(
        [
            new InterfaceRede("Intel Wi-Fi", OperationalStatus.Up, NetworkInterfaceType.Wireless80211,
                [IPAddress.Parse("fe80::1"), IPAddress.Parse("169.254.10.20"), IPAddress.Parse("10.0.0.7")], true),
        ]);

        Assert.Equal(IPAddress.Parse("10.0.0.7"), escolhido);
    }

    [Fact]
    public void Prefere_privado_a_publico_e_com_gateway_a_sem()
    {
        var escolhido = EnderecoLocal.Escolher(
        [
            Rede("200.150.1.1", tipo: NetworkInterfaceType.Ethernet, descricao: "Realtek"),
            Rede("10.1.1.1", descricao: "Intel Wi-Fi sem gateway", gateway: false),
            Rede("192.168.15.3", descricao: "Intel Wi-Fi"),
        ]);

        Assert.Equal(IPAddress.Parse("192.168.15.3"), escolhido);
    }

    [Fact]
    public void Usa_virtual_so_na_falta_de_interface_real()
    {
        var escolhido = EnderecoLocal.Escolher(
        [
            Rede("127.0.0.1", tipo: NetworkInterfaceType.Loopback, descricao: "Loopback"),
            Rede("172.20.0.1", tipo: NetworkInterfaceType.Ethernet, descricao: "vEthernet (WSL)", gateway: false),
        ]);

        Assert.Equal(IPAddress.Parse("172.20.0.1"), escolhido);
    }

    [Fact]
    public void Sem_interface_utilizavel_devolve_null()
    {
        Assert.Null(EnderecoLocal.Escolher(
        [
            Rede("127.0.0.1", tipo: NetworkInterfaceType.Loopback, descricao: "Loopback"),
            Rede("192.168.0.2", status: OperationalStatus.Down),
        ]));
    }
}
