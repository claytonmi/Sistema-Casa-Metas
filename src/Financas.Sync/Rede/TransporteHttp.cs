using System.Net;
using System.Security.Cryptography;
using System.Text;
using Financas.Sync.Contratos;

namespace Financas.Sync.Rede;

/// <summary>
/// Sincronização com o PC por HTTP (spec §8.3/§8.4): <c>POST /sync</c> com o pedido cifrado pela chave do dispositivo.
/// Cada pedido leva um nonce aleatório que o PC amarra ao AAD da resposta: uma resposta gravada de outro pedido não
/// decifra. Conexão em até 3 s, ida e volta em até 15 s; PC fora do ar ou resposta que não é do nosso PC (nem para
/// este pedido) → <see cref="PcNaoEncontradoException"/>.
/// </summary>
public sealed class TransporteHttp(Uri baseUrl, Guid dispositivoId, byte[] chave) : ITransporteSincronizacao
{
    public const string Rota = "/sync";
    public const string CabecalhoDispositivo = "X-Dispositivo";
    public const string MensagemNaoReconhecido = "O computador não reconheceu este celular. Vincule de novo.";

    /// <summary>AAD do pedido.</summary>
    public static byte[] Aad(Guid dispositivoId) => Encoding.UTF8.GetBytes($"{dispositivoId}|{Protocolo.Versao}");

    /// <summary>AAD da resposta (200 e 409): o do pedido mais o nonce que ele trouxe.</summary>
    public static byte[] AadResposta(Guid dispositivoId, Guid nonce) =>
        Encoding.UTF8.GetBytes($"{dispositivoId}|{Protocolo.Versao}|{nonce}");

    public async Task<RespostaSync> SincronizarAsync(PedidoSync p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        var pedido = p with { Nonce = new Guid(RandomNumberGenerator.GetBytes(16)) };
        var aad = Aad(dispositivoId);
        var aadResposta = AadResposta(dispositivoId, pedido.Nonce);
        var (status, corpo) = await RedeHttp.PostarAsync(
            new Uri(baseUrl, Rota), CabecalhoDispositivo, dispositivoId.ToString(), RedeHttp.Cifrar(chave, aad, pedido), ct);

        return status switch
        {
            HttpStatusCode.OK => RedeHttp.Decifrar<RespostaSync>(chave, aadResposta, corpo),
            HttpStatusCode.Conflict => throw new ErroSyncException(RedeHttp.Decifrar<ErroSync>(chave, aadResposta, corpo)),
            // Não é "revogado" (que deixaria o celular só leitura): pode ser outro PC no mesmo endereço.
            HttpStatusCode.Unauthorized => throw new ErroSyncException(new ErroSync("invalido", MensagemNaoReconhecido)),
            _ => throw new PcNaoEncontradoException($"Resposta inesperada do computador ({(int)status}).")
        };
    }
}
