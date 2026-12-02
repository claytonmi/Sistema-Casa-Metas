using Financas.Application.Sincronizacao;
using Financas.Application.Tests.Infra;
using Financas.Application.Usuarios;
using Financas.Domain.Entidades;
using Financas.Sync.Contratos;

namespace Financas.Sync.Tests;

public class VinculoServiceTests
{
    private static async Task<(VinculoService Svc, Guid FamiliaId, Guid UsuarioId)> PrepararAsync(BancoTeste banco)
    {
        var familia = new FamiliaService(banco.Fabrica);
        await familia.ConfigurarAsync("Casa Silva", "Ana");
        var (familiaId, _) = await familia.ObterAsync();
        var usuarioId = (await new UsuarioService(banco.Fabrica).TodosAsync(false)).Single().Id;
        return (new VinculoService(banco.Fabrica, banco.Relogio), familiaId, usuarioId);
    }

    [Fact]
    public async Task Vinculo_JanelaFechada_Recusa()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var (svc, familiaId, usuarioId) = await PrepararAsync(banco);
        Assert.False(svc.JanelaAberta);

        var e = await Assert.ThrowsAsync<ErroSyncException>(() =>
            svc.ConcluirAsync("qualquer", new PedidoVinculo(familiaId, usuarioId, "Moto G")));
        Assert.Equal("invalido", e.Erro.Codigo);

        // Aberta e fechada de novo: o código deixa de valer.
        var codigo = svc.AbrirJanela(usuarioId);
        svc.FecharJanela();
        Assert.False(svc.JanelaAberta);
        await Assert.ThrowsAsync<ErroSyncException>(() =>
            svc.ConcluirAsync(codigo, new PedidoVinculo(familiaId, usuarioId, "Moto G")));
    }

    [Fact]
    public async Task Vinculo_CodigoUsadoDuasVezes_Recusa()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var (svc, familiaId, usuarioId) = await PrepararAsync(banco);
        var codigo = svc.AbrirJanela(usuarioId);

        await svc.ConcluirAsync(codigo, new PedidoVinculo(familiaId, usuarioId, "Moto G"));
        var e = await Assert.ThrowsAsync<ErroSyncException>(() =>
            svc.ConcluirAsync(codigo, new PedidoVinculo(familiaId, usuarioId, "Outro")));
        Assert.Equal("invalido", e.Erro.Codigo);

        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Single(await uow.Dispositivos.TodosAsync());
    }

    [Fact]
    public async Task Vinculo_CriaDispositivoEChaveDerivada()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var (svc, familiaId, usuarioId) = await PrepararAsync(banco);
        Dispositivo? vinculado = null;
        svc.Vinculado += d => vinculado = d;
        var codigo = svc.AbrirJanela(usuarioId);
        Assert.True(svc.JanelaAberta);

        var r = await svc.ConcluirAsync(codigo, new PedidoVinculo(familiaId, usuarioId, "  Moto G de Ana  "));

        await using var uow = await banco.Fabrica.CriarAsync();
        var d = await uow.Dispositivos.ObterAsync(r.DispositivoId);
        Assert.NotNull(d);
        Assert.Equal("Moto G de Ana", d.Nome);
        Assert.Equal(usuarioId, d.UsuarioId);
        Assert.Equal(banco.Relogio.AgoraUtc, d.VinculadoEm);
        Assert.False(d.Revogado);
        var chaveFamilia = await new FamiliaService(banco.Fabrica).ObterChaveAsync();
        Assert.Equal(Chaves.DerivarDispositivo(chaveFamilia, d.Id), r.ChaveDispositivo);
        Assert.Equal("Casa Silva", r.NomeFamilia);
        Assert.Equal("Ana", r.NomeUsuario);
        Assert.Equal(d.Id, vinculado?.Id);
        Assert.False(svc.JanelaAberta);
    }

    [Fact]
    public async Task Vinculo_NomeVazioOuLongo_Normaliza()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var (svc, familiaId, usuarioId) = await PrepararAsync(banco);

        var r1 = await svc.ConcluirAsync(svc.AbrirJanela(usuarioId), new PedidoVinculo(familiaId, usuarioId, "   "));
        var r2 = await svc.ConcluirAsync(svc.AbrirJanela(usuarioId), new PedidoVinculo(familiaId, usuarioId, new string('x', 150)));

        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Equal("Celular", (await uow.Dispositivos.ObterAsync(r1.DispositivoId))!.Nome);
        Assert.Equal(100, (await uow.Dispositivos.ObterAsync(r2.DispositivoId))!.Nome.Length);
    }

    [Fact]
    public async Task Vinculo_CodigoErradoFamiliaOuUsuarioInvalidos_Recusa()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var (svc, familiaId, usuarioId) = await PrepararAsync(banco);

        var codigo = svc.AbrirJanela(usuarioId);
        var errado = await Assert.ThrowsAsync<ErroSyncException>(() =>
            svc.ConcluirAsync(codigo + "x", new PedidoVinculo(familiaId, usuarioId, "Moto G")));
        Assert.Equal("invalido", errado.Erro.Codigo);

        var familia = await Assert.ThrowsAsync<ErroSyncException>(() =>
            svc.ConcluirAsync(codigo, new PedidoVinculo(Guid.NewGuid(), usuarioId, "Moto G")));
        Assert.Equal("familia", familia.Erro.Codigo);

        var usuario = await Assert.ThrowsAsync<ErroSyncException>(() =>
            svc.ConcluirAsync(svc.AbrirJanela(usuarioId), new PedidoVinculo(familiaId, Guid.NewGuid(), "Moto G")));
        Assert.Equal("invalido", usuario.Erro.Codigo);

        // Abrir de novo troca o código: o anterior não vale mais.
        var antigo = svc.AbrirJanela(usuarioId);
        var novo = svc.AbrirJanela(usuarioId);
        Assert.NotEqual(antigo, novo);
        await Assert.ThrowsAsync<ErroSyncException>(() =>
            svc.ConcluirAsync(antigo, new PedidoVinculo(familiaId, usuarioId, "Moto G")));
        await svc.ConcluirAsync(novo, new PedidoVinculo(familiaId, usuarioId, "Moto G"));

        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Single(await uow.Dispositivos.TodosAsync());
    }
}
