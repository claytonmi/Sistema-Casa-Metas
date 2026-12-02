using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Financas.Sync.Contratos;

namespace Financas.Sync.Rede;

/// <summary>
/// Ida e volta HTTP cifrada, comum ao transporte de sincronização e ao cliente de vínculo. Manda a versão do protocolo
/// em claro; 426 (versão diferente), 400 (pedido mal formado) e 500 (erro no PC) viram <see cref="ErroSyncException"/>
/// aqui mesmo.
/// </summary>
internal static class RedeHttp
{
    /// <summary>Limite da ida e volta inteira.</summary>
    public static readonly TimeSpan Tempo = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Limite só para abrir a conexão: no Wi-Fi de casa o PC atende em milissegundos; um endereço que não atende
    /// (PC desligado, outra rede) desiste logo em vez de prender a tela pelos 15 s.
    /// </summary>
    public static readonly TimeSpan TempoConexao = TimeSpan.FromSeconds(3);

    public const string MensagemPedidoInvalido = "Pedido inválido. Atualize o app e tente de novo.";

    public static async Task<(HttpStatusCode Status, byte[] Corpo)> PostarAsync(
        Uri url, string cabecalho, string valor, byte[] corpo, CancellationToken ct)
    {
        using var http = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TempoConexao }) { Timeout = Tempo };
        using var pedido = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(corpo) };
        pedido.Headers.Add(cabecalho, valor);
        pedido.Headers.Add(Protocolo.CabecalhoVersao, Protocolo.Versao.ToString(CultureInfo.InvariantCulture));
        HttpStatusCode status;
        byte[] resposta;
        try
        {
            using var r = await http.SendAsync(pedido, ct);
            (status, resposta) = (r.StatusCode, await r.Content.ReadAsByteArrayAsync(ct));
        }
        catch (HttpRequestException ex)
        {
            throw new PcNaoEncontradoException("Sem resposta do computador.", ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested) // limite de conexão ou da ida e volta
        {
            throw new PcNaoEncontradoException("O computador não respondeu a tempo.", ex);
        }

        // Respostas comuns às duas rotas, que não dependem de chave.
        if (status == HttpStatusCode.UpgradeRequired)
            throw new ErroSyncException(Protocolo.ErroVersao(Protocolo.Versao, LerVersaoPc(resposta)));
        if (status == HttpStatusCode.InternalServerError)
            throw new ErroSyncException(new ErroSync("servidor", "Erro no computador. Tente de novo."));
        if (status == HttpStatusCode.BadRequest)
            throw new ErroSyncException(new ErroSync("pedido", MensagemPedidoInvalido));
        return (status, resposta);
    }

    /// <summary>Corpo do 426: <c>{"versaoPc":N}</c> em claro. Ilegível → não é o nosso PC.</summary>
    private static int LerVersaoPc(byte[] corpo)
    {
        try
        {
            using var json = JsonDocument.Parse(corpo);
            if (json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("versaoPc", out var v) && v.TryGetInt32(out var versao))
                return versao;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
        throw new PcNaoEncontradoException("Resposta não reconhecida do computador.");
    }

    public static byte[] Cifrar<T>(byte[] chave, byte[] aad, T valor) =>
        Envelope.Cifrar(chave, aad, JsonSerializer.SerializeToUtf8Bytes(valor));

    /// <summary>Resposta que não decifra com a nossa chave não veio do nosso PC: é tratada como PC ausente.</summary>
    public static T Decifrar<T>(byte[] chave, byte[] aad, byte[] corpo)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(Envelope.Decifrar(chave, aad, corpo))
                ?? throw new PcNaoEncontradoException("Resposta vazia do computador.");
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            throw new PcNaoEncontradoException("Resposta não reconhecida do computador.", ex);
        }
    }
}
