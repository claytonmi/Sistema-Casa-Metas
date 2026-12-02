using System.Net.Sockets;
using Financas.Application.Sincronizacao.Celular;
using Financas.Sync.Contratos;
using Financas.Sync.Rede;

namespace Financas.Mobile.Infra;

/// <summary>
/// Rede real. A descoberta manda broadcast para 255.255.255.255:47801 e o PC responde direto (unicast) para o
/// celular, então não é preciso MulticastLock nem permissão de Wi-Fi: só INTERNET.
/// </summary>
public sealed class RedeCelular : IRedeCelular
{
    public async Task<Uri?> ProcurarPcAsync(Guid familiaId, TimeSpan espera, CancellationToken ct)
    {
        try { return await new ClienteDescoberta().ProcurarAsync(familiaId, espera, ct); }
        catch (SocketException) { return null; } // sem Wi-Fi: o sincronizador tenta o último endereço
    }

    public ITransporteSincronizacao CriarTransporte(Uri pc, Guid dispositivoId, byte[] chave) => new TransporteHttp(pc, dispositivoId, chave);

    public Task<RespostaVinculo> VincularAsync(Convite convite, string nomeAparelho, CancellationToken ct) =>
        new ClienteVinculo().VincularAsync(convite, nomeAparelho, ct);
}
