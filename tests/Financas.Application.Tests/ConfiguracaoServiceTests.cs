using Financas.Application.Configuracoes;
using Financas.Application.Tests.Infra;

namespace Financas.Application.Tests;

public class ConfiguracaoServiceTests
{
    [Fact]
    public async Task Tema_PadraoSistema_EPersiste()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var svc = new ConfiguracaoService(banco.Fabrica);
        Assert.Equal(TemaApp.Sistema, await svc.ObterTemaAsync());
        await svc.DefinirTemaAsync(TemaApp.Escuro);
        Assert.Equal(TemaApp.Escuro, await new ConfiguracaoService(banco.Fabrica).ObterTemaAsync());
        await svc.DefinirTemaAsync(TemaApp.Claro);
        Assert.Equal(TemaApp.Claro, await svc.ObterTemaAsync());
    }

    [Fact]
    public async Task Tema_ValorDesconhecido_VoltaASistema()
    {
        await using var banco = await BancoTeste.CriarAsync();
        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            await uow.Configuracoes.DefinirAsync("Tema", "Roxo");
            await uow.SalvarAsync();
        }
        Assert.Equal(TemaApp.Sistema, await new ConfiguracaoService(banco.Fabrica).ObterTemaAsync());
    }
}
