using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Financas.Sync.Contratos;

public static class Chaves
{
    private static readonly byte[] InfoDispositivo = Encoding.ASCII.GetBytes("casa-metas/dispositivo/v1");
    private static readonly byte[] InfoVinculo = Encoding.ASCII.GetBytes("casa-metas/vinculo/v1");

    /// <summary>HKDF-SHA256 de 32 bytes. O salt é <c>dispositivoId.ToByteArray()</c> (layout .NET, consistente entre PC e celular pois ambos usam esta biblioteca).</summary>
    public static byte[] DerivarDispositivo(byte[] chaveFamilia, Guid dispositivoId) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, chaveFamilia, 32, dispositivoId.ToByteArray(), InfoDispositivo);

    /// <summary>HKDF-SHA256 de 32 bytes a partir do código do QR (UTF-8), sem salt.</summary>
    public static byte[] DerivarVinculo(string codigo) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(codigo), 32, null, InfoVinculo);

    /// <summary>16 bytes aleatórios em base64url sem padding.</summary>
    public static string NovoCodigoVinculo() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
}
