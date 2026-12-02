using System.Net;
using System.Text;
using Financas.Sync.Contratos;

namespace Financas.Sync.Rede;

/// <summary>
/// Sincronização com o PC por HTTP (spec §8.3/§8.4): <c>POST /sync</c> com o pedido cifrado pela chave do dispositivo.
/// Timeout de 15 s; PC fora do ar ou resposta que não é do nosso PC → <see cref="PcNaoEncontradoException"/>.
/// </summary>
public sealed class TransporteHttp(Uri baseUrl, Guid dispositivoId, byte[] chave) : ITransporteSincronizacao
{
    public const string Rota = "/sync";
    public const string CabecalhoDispositivo = "X-Dispositivo";
    public const string MensagemNaoReconhecido = "O computador não reconheceu este celular. Vincule de novo.";

    public static byte[] Aad(Guid dispositivoId) => Encoding.UTF8.GetBytes($"{dispositivoId}|{Protocolo.Versao}");

    public async Task<RespostaSync> SincronizarAsync(PedidoSync p, CancellationToken ct)
    {
        var aad = Aad(dispositivoId);
        var (status, corpo) = await RedeHttp.PostarAsync(
            new Uri(baseUrl, Rota), CabecalhoDispositivo, dispositivoId.ToString(), RedeHttp.Cifrar(chave, aad, p), ct);

        return status switch
        {
            HttpStatusCode.OK => RedeHttp.Decifrar<RespostaSync>(chave, aad, corpo),
            HttpStatusCode.Conflict => throw new ErroSyncException(RedeHttp.Decifrar<ErroSync>(chave, aad, corpo)),
            // Não é "revogado" (que deixaria o celular só leitura): pode ser outro PC no mesmo endereço.
            HttpStatusCode.Unauthorized => throw new ErroSyncException(new ErroSync("invalido", MensagemNaoReconhecido)),
            _ => throw new PcNaoEncontradoException($"Resposta inesperada do computador ({(int)status}).")
        };
    }
}
