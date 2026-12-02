using System.Net;
using System.Net.Sockets;
using Financas.Sync.Contratos;

namespace Financas.Sync.Rede;

/// <summary>
/// Procura o PC da família por broadcast UDP (spec §8.3). Por padrão pergunta em 255.255.255.255:47801; os destinos
/// são parâmetro (o teste usa loopback). Respostas de outra família são ignoradas.
/// </summary>
public sealed class ClienteDescoberta
{
    /// <summary>Intervalo entre reenvios da pergunta (UDP pode se perder).</summary>
    private static readonly TimeSpan Reenvio = TimeSpan.FromMilliseconds(500);

    private readonly IPEndPoint[] _destinos;

    public ClienteDescoberta(params IPEndPoint[] destinos) =>
        _destinos = destinos.Length > 0 ? destinos : [new IPEndPoint(IPAddress.Broadcast, Protocolo.PortaUdp)];

    /// <summary>Endereço base do PC (ex.: http://192.168.0.10:47800/), ou null se ninguém da família respondeu em <paramref name="espera"/>.</summary>
    public async Task<Uri?> ProcurarAsync(Guid familiaId, TimeSpan espera, CancellationToken ct)
    {
        var local = _destinos.All(d => IPAddress.IsLoopback(d.Address)) ? IPAddress.Loopback : IPAddress.Any;
        using var udp = new UdpClient(new IPEndPoint(local, 0)) { EnableBroadcast = true };
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(espera);
        var pergunta = Descoberta.Pergunta();
        try
        {
            while (true)
            {
                foreach (var destino in _destinos)
                {
                    try { await udp.SendAsync(pergunta, destino, limite.Token); }
                    catch (SocketException) { } // sem rede agora: tenta de novo no próximo reenvio
                }

                using var rodada = CancellationTokenSource.CreateLinkedTokenSource(limite.Token);
                rodada.CancelAfter(Reenvio);
                try
                {
                    while (true)
                    {
                        UdpReceiveResult r;
                        // No Windows, um destino sem ninguém ouvindo volta como ConnectionReset no próximo recebimento.
                        try { r = await udp.ReceiveAsync(rodada.Token); }
                        catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset) { continue; }
                        if (Descoberta.TentarLerResposta(r.Buffer, out var familia, out var porta) && familia == familiaId)
                            return new UriBuilder(Uri.UriSchemeHttp, r.RemoteEndPoint.Address.ToString(), porta).Uri;
                    }
                }
                catch (OperationCanceledException) when (!limite.IsCancellationRequested) { } // hora de reenviar
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }
}
