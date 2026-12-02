using System.Security.Cryptography;

namespace Financas.Sync.Contratos;

/// <summary>AES-GCM. Formato: nonce(12) | tag(16) | cifrado.</summary>
public static class Envelope
{
    private const int Nonce = 12;
    private const int Tag = 16;

    public static byte[] Cifrar(byte[] chave, ReadOnlySpan<byte> aad, byte[] texto)
    {
        var saida = new byte[Nonce + Tag + texto.Length];
        var nonce = saida.AsSpan(0, Nonce);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(chave, Tag);
        aes.Encrypt(nonce, texto, saida.AsSpan(Nonce + Tag), saida.AsSpan(Nonce, Tag), aad);
        return saida;
    }

    public static byte[] Decifrar(byte[] chave, ReadOnlySpan<byte> aad, byte[] cifrado)
    {
        if (cifrado.Length < Nonce + Tag) throw new CryptographicException("Envelope truncado.");
        var texto = new byte[cifrado.Length - Nonce - Tag];
        using var aes = new AesGcm(chave, Tag);
        aes.Decrypt(cifrado.AsSpan(0, Nonce), cifrado.AsSpan(Nonce + Tag), cifrado.AsSpan(Nonce, Tag), texto, aad);
        return texto;
    }
}
