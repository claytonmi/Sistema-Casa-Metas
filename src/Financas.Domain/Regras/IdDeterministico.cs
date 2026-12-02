using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Financas.Domain.Regras;

/// <summary>Ids UUID versão 5 (RFC 9562, SHA-1) para que PC e celular gerem o mesmo Id para a mesma ocorrência.</summary>
public static class IdDeterministico
{
    public static Guid Criar(Guid espaco, string nome)
    {
        var ns = ParaBytesRede(espaco);
        var nomeBytes = Encoding.UTF8.GetBytes(nome);
        var entrada = new byte[ns.Length + nomeBytes.Length];
        ns.CopyTo(entrada, 0);
        nomeBytes.CopyTo(entrada, ns.Length);

        var hash = SHA1.HashData(entrada);
        var b = new byte[16];
        Array.Copy(hash, b, 16);
        b[6] = (byte)((b[6] & 0x0F) | 0x50);
        b[8] = (byte)((b[8] & 0x3F) | 0x80);
        return DeBytesRede(b);
    }

    public static Guid Ocorrencia(Guid recorrenciaId, DateOnly competencia)
        => Criar(recorrenciaId, "m:" + competencia.ToString("yyyy-MM", CultureInfo.InvariantCulture));

    public static Guid Parcela(Guid recorrenciaId, int numero)
        => Criar(recorrenciaId, "p:" + numero.ToString(CultureInfo.InvariantCulture));

    public static Guid Divisao(Guid recorrenciaAntigaId, DateOnly corte)
        => Criar(recorrenciaAntigaId, "d:" + corte.ToString("yyyy-MM", CultureInfo.InvariantCulture));

    private static byte[] ParaBytesRede(Guid g)
    {
        var b = g.ToByteArray(); // little-endian nos 3 primeiros campos
        (b[0], b[3]) = (b[3], b[0]);
        (b[1], b[2]) = (b[2], b[1]);
        (b[4], b[5]) = (b[5], b[4]);
        (b[6], b[7]) = (b[7], b[6]);
        return b;
    }

    private static Guid DeBytesRede(byte[] b)
    {
        var c = (byte[])b.Clone();
        (c[0], c[3]) = (c[3], c[0]);
        (c[1], c[2]) = (c[2], c[1]);
        (c[4], c[5]) = (c[5], c[4]);
        (c[6], c[7]) = (c[7], c[6]);
        return new Guid(c);
    }
}
