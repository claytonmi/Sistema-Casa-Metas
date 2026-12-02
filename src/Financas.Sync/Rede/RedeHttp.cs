using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Financas.Sync.Contratos;

namespace Financas.Sync.Rede;

/// <summary>Ida e volta HTTP cifrada, comum ao transporte de sincronização e ao cliente de vínculo.</summary>
internal static class RedeHttp
{
    public static readonly TimeSpan Tempo = TimeSpan.FromSeconds(15);

    public static async Task<(HttpStatusCode Status, byte[] Corpo)> PostarAsync(
        Uri url, string cabecalho, string valor, byte[] corpo, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = Tempo };
        using var pedido = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(corpo) };
        pedido.Headers.Add(cabecalho, valor);
        try
        {
            using var resposta = await http.SendAsync(pedido, ct);
            return (resposta.StatusCode, await resposta.Content.ReadAsByteArrayAsync(ct));
        }
        catch (HttpRequestException ex)
        {
            throw new PcNaoEncontradoException("Sem resposta do computador.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new PcNaoEncontradoException("O computador não respondeu a tempo.", ex);
        }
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
