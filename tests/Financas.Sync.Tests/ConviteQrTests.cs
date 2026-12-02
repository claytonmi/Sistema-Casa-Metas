using System.Text;
using Financas.Sync.Contratos;

namespace Financas.Sync.Tests;

public class ConviteQrTests
{
    private static readonly Guid F = Guid.NewGuid();
    private static readonly Guid U = Guid.NewGuid();

    private static string Url(string nome = "Família Ilíbio", string codigo = "abc-_123") =>
        ConviteQr.Montar("192.168.0.10", 47800, F, nome, U, codigo);

    [Fact]
    public void ConviteQr_IdaEVolta_ComNomeAcentuado()
    {
        Assert.True(ConviteQr.TentarLer(Url(), out var c));
        Assert.Equal(F, c.FamiliaId);
        Assert.Equal(U, c.UsuarioId);
        Assert.Equal("Família Ilíbio", c.NomeFamilia);
        Assert.Equal("abc-_123", c.Codigo);
        Assert.Equal(new Uri("http://192.168.0.10:47800/"), c.BaseUrl);
    }

    [Fact]
    public void ConviteQr_CodigoFicaNoFragmento()
    {
        var url = Url();
        Assert.Equal("/app", new Uri(url).PathAndQuery);
        Assert.DoesNotContain("abc-_123", new Uri(url).GetLeftPart(UriPartial.Path));
        Assert.Contains("#v=1&", url);
    }

    [Fact]
    public void ConviteQr_HostPorNome_Funciona()
    {
        var url = ConviteQr.Montar("meupc.local", 47800, F, "Casa", U, "x");
        Assert.True(ConviteQr.TentarLer(url, out var c));
        Assert.Equal("meupc.local", c.BaseUrl.Host);
    }

    [Fact]
    public void ConviteQr_UrlDeOutroSite_Rejeita()
    {
        Assert.False(ConviteQr.TentarLer("https://exemplo.com", out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("lixo")]
    public void ConviteQr_Invalidas_Rejeitam(string url)
    {
        Assert.False(ConviteQr.TentarLer(url, out _));
    }

    [Fact]
    public void ConviteQr_EsquemaNaoHttp_Rejeita() =>
        Assert.False(ConviteQr.TentarLer(Url().Replace("http://", "https://"), out _));

    [Fact]
    public void ConviteQr_SemCaminhoApp_Rejeita() =>
        Assert.False(ConviteQr.TentarLer(Url().Replace("/app#", "/outro#"), out _));

    [Fact]
    public void ConviteQr_SemFragmento_Rejeita() =>
        Assert.False(ConviteQr.TentarLer("http://192.168.0.10:47800/app", out _));

    [Fact]
    public void ConviteQr_ParametroFaltando_Rejeita()
    {
        var url = Url();
        var semU = url[..url.IndexOf("&u=")];
        Assert.False(ConviteQr.TentarLer(semU, out _));
    }

    [Fact]
    public void ConviteQr_VersaoDiferente_Rejeita() =>
        Assert.False(ConviteQr.TentarLer(Url().Replace("v=1", "v=2"), out _));

    [Fact]
    public void ConviteQr_GuidInvalido_Rejeita() =>
        Assert.False(ConviteQr.TentarLer(Url().Replace(F.ToString(), "nao-e-guid"), out _));

    [Fact]
    public void ConviteQr_CodigoVazio_Rejeita() =>
        Assert.False(ConviteQr.TentarLer(Url(codigo: ""), out _));
}

public class DescobertaTests
{
    [Fact]
    public void Descoberta_IdaEVolta()
    {
        Assert.Equal("CASAMETAS?1", Encoding.ASCII.GetString(Descoberta.Pergunta()));
        Assert.True(Descoberta.EhPergunta(Descoberta.Pergunta()));
        Assert.False(Descoberta.EhPergunta("outra"u8));
        var f = Guid.NewGuid();
        Assert.True(Descoberta.TentarLerResposta(Descoberta.Resposta(f, 47800), out var f2, out var p));
        Assert.Equal(f, f2);
        Assert.Equal(47800, p);
    }

    [Theory]
    [InlineData("")]
    [InlineData("lixo")]
    [InlineData("{\"f\":\"x\",\"p\":1}")]
    [InlineData("{\"f\":\"00000000-0000-0000-0000-000000000001\"}")]
    [InlineData("[1,2]")]
    [InlineData("{\"f\":\"00000000-0000-0000-0000-000000000001\",\"p\":0}")]
    [InlineData("{\"f\":\"00000000-0000-0000-0000-000000000001\",\"p\":-1}")]
    [InlineData("{\"f\":\"00000000-0000-0000-0000-000000000001\",\"p\":65536}")]
    public void Descoberta_Lixo_RetornaFalse(string s)
    {
        Assert.False(Descoberta.TentarLerResposta(Encoding.UTF8.GetBytes(s), out _, out _));
    }
}
