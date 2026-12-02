using System.Security.Cryptography;
using Financas.Sync.Contratos;

namespace Financas.Sync.Tests;

public class CriptoTests
{
    private static byte[] Chave() => RandomNumberGenerator.GetBytes(32);

    [Fact]
    public void Envelope_IdaEVolta()
    {
        var chave = Chave();
        var aad = new byte[] { 1, 2, 3 };
        var texto = "olá, família"u8.ToArray();
        var cifrado = Envelope.Cifrar(chave, aad, texto);
        Assert.Equal(12 + 16 + texto.Length, cifrado.Length);
        Assert.Equal(texto, Envelope.Decifrar(chave, aad, cifrado));
    }

    [Fact]
    public void Envelope_ChaveErrada_Falha()
    {
        var cifrado = Envelope.Cifrar(Chave(), new byte[] { 1 }, new byte[] { 9, 9 });
        Assert.ThrowsAny<CryptographicException>(() => Envelope.Decifrar(Chave(), new byte[] { 1 }, cifrado));
    }

    [Fact]
    public void Envelope_AadDiferente_Falha()
    {
        var chave = Chave();
        var cifrado = Envelope.Cifrar(chave, new byte[] { 1 }, new byte[] { 9, 9 });
        Assert.ThrowsAny<CryptographicException>(() => Envelope.Decifrar(chave, new byte[] { 2 }, cifrado));
    }

    [Fact]
    public void Envelope_Truncado_Falha()
    {
        Assert.ThrowsAny<CryptographicException>(() => Envelope.Decifrar(Chave(), ReadOnlySpan<byte>.Empty, new byte[10]));
    }

    [Fact]
    public void DerivarDispositivo_EhDeterministicoEDifereEntreDispositivos()
    {
        var familia = Chave();
        var d1 = Guid.NewGuid();
        var d2 = Guid.NewGuid();
        var a = Chaves.DerivarDispositivo(familia, d1);
        Assert.Equal(32, a.Length);
        Assert.Equal(a, Chaves.DerivarDispositivo(familia, d1));
        Assert.NotEqual(a, Chaves.DerivarDispositivo(familia, d2));
    }

    [Fact]
    public void Vinculo_CodigoNovoEDerivacaoDeterministica()
    {
        var c = Chaves.NovoCodigoVinculo();
        Assert.Equal(22, c.Length);
        Assert.DoesNotContain('=', c);
        Assert.DoesNotContain('+', c);
        Assert.DoesNotContain('/', c);
        Assert.Equal(Chaves.DerivarVinculo(c), Chaves.DerivarVinculo(c));
        Assert.NotEqual(Chaves.DerivarVinculo(c), Chaves.DerivarVinculo(Chaves.NovoCodigoVinculo()));
    }
}
