using System.Net;
using System.Text;
using Financas.Sync.Contratos;

namespace Financas.Sync.Rede;

/// <summary>
/// Troca o código do QR pela chave do dispositivo (spec §8.4): <c>POST /vincular</c> cifrado com a chave derivada do
/// código. Timeout de 15 s; PC fora do ar → <see cref="PcNaoEncontradoException"/>.
/// </summary>
public sealed class ClienteVinculo
{
    public const string Rota = "/vincular";
    public const string CabecalhoFamilia = "X-Familia";
    public static byte[] Aad => Encoding.UTF8.GetBytes("vinculo|1");

    private const string MensagemCodigo =
        "Código de vínculo inválido ou expirado. Abra \"Adicionar celular\" no computador e leia o QR de novo.";

    public async Task<RespostaVinculo> VincularAsync(Convite c, string nomeAparelho, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        var chave = Chaves.DerivarVinculo(c.Codigo);
        var pedido = new PedidoVinculo(c.FamiliaId, c.UsuarioId, nomeAparelho);
        var (status, corpo) = await RedeHttp.PostarAsync(
            new Uri(c.BaseUrl, Rota), CabecalhoFamilia, c.FamiliaId.ToString(), RedeHttp.Cifrar(chave, Aad, pedido), ct);

        return status switch
        {
            HttpStatusCode.OK => RedeHttp.Decifrar<RespostaVinculo>(chave, Aad, corpo),
            HttpStatusCode.Conflict => throw new ErroSyncException(RedeHttp.Decifrar<ErroSync>(chave, Aad, corpo)),
            HttpStatusCode.NotFound or HttpStatusCode.Unauthorized => throw new ErroSyncException(new ErroSync("invalido", MensagemCodigo)),
            _ => throw new PcNaoEncontradoException($"Resposta inesperada do computador ({(int)status}).")
        };
    }
}
