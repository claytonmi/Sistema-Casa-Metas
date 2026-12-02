using System.IO;
using Financas.App.Infra;

namespace Financas.App.Tests;

public class InstanciaUnicaTests
{
    [Fact]
    public void Nomes_sao_da_sessao_e_iguais_para_o_mesmo_banco_ignorando_caixa()
    {
        var a = InstanciaUnica.Nomes(@"C:\Dados\financas.db");
        var b = InstanciaUnica.Nomes(@"c:\DADOS\Financas.db");
        Assert.Equal(a, b);
        Assert.StartsWith(@"Local\SistemaCasaMetas-", a.Mutex);
        Assert.NotEqual(a.Mutex, a.Evento);
    }

    [Fact]
    public void Nomes_diferem_para_bancos_diferentes()
    {
        Assert.NotEqual(InstanciaUnica.Nomes(@"C:\Dados\financas.db").Mutex, InstanciaUnica.Nomes(@"C:\Teste\financas.db").Mutex);
    }

    [Fact]
    public void Segunda_obtencao_sinaliza_a_primeira_e_retorna_null()
    {
        var banco = Path.Combine(Path.GetTempPath(), $"instancia-{Guid.NewGuid():N}.db");
        using var primeira = InstanciaUnica.Obter(banco);
        Assert.NotNull(primeira);
        using var pedido = new ManualResetEventSlim();
        primeira!.OuvirPedidos(pedido.Set);

        // O mutex é por thread dona; outra thread simula outra execução do programa.
        var segunda = Task.Run(() => InstanciaUnica.Obter(banco)).GetAwaiter().GetResult();

        Assert.Null(segunda);
        Assert.True(pedido.Wait(TimeSpan.FromSeconds(5)));
    }
}
