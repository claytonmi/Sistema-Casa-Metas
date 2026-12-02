using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Financas.Sync.Servidor;

/// <summary>Retrato de uma interface de rede, só com o que importa para escolher o endereço do QR.</summary>
public sealed record InterfaceRede(
    string Descricao, OperationalStatus Status, NetworkInterfaceType Tipo, IReadOnlyList<IPAddress> Enderecos,
    bool TemGateway);

/// <summary>Endereço IPv4 deste PC na rede local, para o celular alcançá-lo (vai no QR de "Adicionar celular").</summary>
public static class EnderecoLocal
{
    private static readonly string[] MarcasVirtuais =
        ["virtual", "vethernet", "hyper-v", "vmware", "virtualbox", "wsl", "docker", "tap-", "tunnel", "vpn", "loopback"];

    /// <summary>Endereço escolhido entre as interfaces atuais do sistema (null se não houver rede).</summary>
    public static IPAddress? Atual()
    {
        try
        {
            return Escolher(NetworkInterface.GetAllNetworkInterfaces().Select(Retratar).ToList());
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    /// <summary>
    /// IPv4 de interface ativa (Up), nunca loopback, túnel ou link-local. Preferência: interface real antes de
    /// virtual; endereço privado antes de público; interface com gateway antes de sem.
    /// </summary>
    public static IPAddress? Escolher(IEnumerable<InterfaceRede> interfaces) =>
        interfaces
            .Where(i => i.Status == OperationalStatus.Up
                        && i.Tipo is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .SelectMany(i => i.Enderecos.Where(Utilizavel).Select(ip => (Interface: i, Ip: ip)))
            .OrderBy(x => Virtual(x.Interface) ? 1 : 0)
            .ThenBy(x => Privado(x.Ip) ? 0 : 1)
            .ThenBy(x => x.Interface.TemGateway ? 0 : 1)
            .Select(x => x.Ip)
            .FirstOrDefault();

    private static InterfaceRede Retratar(NetworkInterface n)
    {
        var props = n.GetIPProperties();
        return new InterfaceRede(
            $"{n.Name} {n.Description}", n.OperationalStatus, n.NetworkInterfaceType,
            props.UnicastAddresses.Select(u => u.Address).ToList(),
            props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork
                                            && !g.Address.Equals(IPAddress.Any)));
    }

    private static bool Utilizavel(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip)) return false;
        var b = ip.GetAddressBytes();
        return !(b[0] == 169 && b[1] == 254);
    }

    private static bool Privado(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
    }

    private static bool Virtual(InterfaceRede i)
    {
        var d = i.Descricao.ToLowerInvariant();
        return MarcasVirtuais.Any(d.Contains);
    }
}
