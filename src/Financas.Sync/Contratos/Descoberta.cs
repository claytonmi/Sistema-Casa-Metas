using System.Text;
using System.Text.Json;

namespace Financas.Sync.Contratos;

public static class Descoberta
{
    private static readonly byte[] PerguntaBytes = Encoding.ASCII.GetBytes("CASAMETAS?1");

    public static byte[] Pergunta() => (byte[])PerguntaBytes.Clone();

    public static bool EhPergunta(ReadOnlySpan<byte> b) => b.SequenceEqual(PerguntaBytes);

    public static byte[] Resposta(Guid familiaId, int porta) =>
        JsonSerializer.SerializeToUtf8Bytes(new { f = familiaId, p = porta });

    public static bool TentarLerResposta(ReadOnlySpan<byte> b, out Guid familiaId, out int porta)
    {
        familiaId = default;
        porta = 0;
        try
        {
            using var doc = JsonDocument.Parse(b.ToArray());
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object) return false;
            if (!raiz.TryGetProperty("f", out var f) || f.ValueKind != JsonValueKind.String || !f.TryGetGuid(out familiaId)) return false;
            if (!raiz.TryGetProperty("p", out var p) || p.ValueKind != JsonValueKind.Number || !p.TryGetInt32(out porta)) return false;
            if (porta is < 1 or > 65535) { familiaId = default; porta = 0; return false; }
            return true;
        }
        catch (JsonException) { familiaId = default; porta = 0; return false; }
    }
}
