using Financas.Application.Tests.Infra;
using Financas.Application.Usuarios;

namespace Financas.Application.Tests;

public class FamiliaServiceTests
{
    [Fact]
    public async Task Configurar_GeraChaveDe32BytesUmaVezSo()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var svc = new FamiliaService(banco.Fabrica);
        Assert.False(await svc.EstaConfiguradaAsync());

        await svc.ConfigurarAsync("Família Silva", "Clayton");
        var (id, nome) = await svc.ObterAsync();
        var chave = await svc.ObterChaveAsync();
        Assert.True(await svc.EstaConfiguradaAsync());
        Assert.Equal(32, chave.Length);
        Assert.Equal("Família Silva", nome);

        await svc.ConfigurarAsync("Os Silva", "Outro");
        var (id2, nome2) = await svc.ObterAsync();
        Assert.Equal(id, id2);
        Assert.Equal(chave, await svc.ObterChaveAsync());
        Assert.Equal("Os Silva", nome2);
    }

    [Fact]
    public async Task Configurar_DaNomeAoUsuarioDono()
    {
        await using var banco = await BancoTeste.CriarAsync();
        await new FamiliaService(banco.Fabrica).ConfigurarAsync("Silva", "  Clayton ");
        var usuarios = await new UsuarioService(banco.Fabrica).TodosAsync(true);
        Assert.Equal("Clayton", Assert.Single(usuarios).Nome);
    }
}
