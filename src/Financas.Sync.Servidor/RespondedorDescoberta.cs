using System.Net;
using System.Net.Sockets;
using Financas.Sync.Contratos;

namespace Financas.Sync.Servidor;

/// <summary>Responde à pergunta de descoberta UDP (spec §8.3) com a família e a porta TCP do servidor, até ser cancelado.</summary>
public sealed class RespondedorDescoberta(Guid familiaId, int portaTcp)
{
    /// <summary>Escuta em todas as interfaces. Porta ocupada → <see cref="SocketException"/> na própria chamada.</summary>
    public Task ExecutarAsync(int portaUdp, CancellationToken ct) => ExecutarAsync(portaUdp, IPAddress.Any, ct);

    /// <summary>A porta é aberta já na chamada (falha síncrona); a Task devolvida é o laço de respostas.</summary>
    public Task ExecutarAsync(int portaUdp, IPAddress endereco, CancellationToken ct) =>
        ResponderAsync(new UdpClient(new IPEndPoint(endereco, portaUdp)), ct);

    private async Task ResponderAsync(UdpClient udp, CancellationToken ct)
    {
        using var _ = udp;
        var resposta = Descoberta.Resposta(familiaId, portaTcp);
        try
        {
            while (true)
            {
                UdpReceiveResult r;
                // No Windows, responder a quem já fechou volta como ConnectionReset no próximo recebimento.
                try { r = await udp.ReceiveAsync(ct); }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset) { continue; }
                if (!Descoberta.EhPergunta(r.Buffer)) continue;
                try { await udp.SendAsync(resposta, r.RemoteEndPoint, ct); }
                catch (SocketException) { } // quem perguntou sumiu: segue atendendo os demais
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }
}
