using Financas.Application.Lancamentos;
using Financas.Application.Tests.Infra;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Tests;

public class SincronizacaoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 1);

    private static async Task<Guid> CategoriaDespesaAsync(BancoTeste banco)
    {
        await using var uow = await banco.Fabrica.CriarAsync();
        return (await uow.Categorias.TodasAsync()).First(c => c.Tipo == TipoLancamento.Despesa).Id;
    }

    private static async Task<Guid> CriarUnicoAsync(BancoTeste banco, string descricao = "Conta")
    {
        var svc = new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica));
        return await svc.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, descricao, 100m, await CategoriaDespesaAsync(banco), new DateOnly(2026, 12, 10), TipoRepeticao.Unico));
    }

    private static async Task<Lancamento> LerAsync(BancoTeste banco, Guid id)
    {
        await using var uow = await banco.Fabrica.CriarAsync();
        return (await uow.Lancamentos.ObterIncluindoExcluidosAsync(id))!;
    }

    [Fact]
    public async Task Remover_MarcaExcluidoESomeDasConsultas()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var id = await CriarUnicoAsync(banco);

        await new EdicaoService(banco.Fabrica).ExcluirAsync(id, EscopoAlteracao.SoEste);

        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Empty(await uow.Lancamentos.DoPeriodoAsync(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));
        Assert.Null(await uow.Lancamentos.ObterAsync(id));
        Assert.Contains(id, await uow.Lancamentos.IdsExistentesAsync([id]));
        Assert.True((await uow.Lancamentos.ObterIncluindoExcluidosAsync(id))!.Excluido);
    }

    [Fact]
    public async Task Pc_CadaGravacaoRecebeVersaoCrescente()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var id1 = await CriarUnicoAsync(banco, "A");
        var id2 = await CriarUnicoAsync(banco, "B");

        var v1 = (await LerAsync(banco, id1)).Versao;
        var v2 = (await LerAsync(banco, id2)).Versao;
        Assert.True(v1 > 0);
        Assert.True(v2 > v1);
        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Equal(v2.ToString(), await uow.Configuracoes.ObterAsync("Sync.UltimaVersao"));
    }

    [Fact]
    public async Task Pc_DarBaixa_GravaVersaoPagamento()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var id = await CriarUnicoAsync(banco);
        var criada = await LerAsync(banco, id);
        Assert.Equal(0, criada.VersaoPagamento);

        await new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica)).DarBaixaAsync(id, Hoje, 100m);

        var l = await LerAsync(banco, id);
        Assert.True(l.Versao > criada.Versao);
        Assert.Equal(l.Versao, l.VersaoPagamento);

        // Uma edição posterior muda a Versao, mas não a VersaoPagamento.
        await new EdicaoService(banco.Fabrica).EditarAsync(id,
            new AlteracaoLancamento("Conta", 100m, l.CategoriaId, l.DataVencimento, "obs"), EscopoAlteracao.SoEste);
        var depois = await LerAsync(banco, id);
        Assert.True(depois.Versao > l.Versao);
        Assert.Equal(l.VersaoPagamento, depois.VersaoPagamento);
    }

    [Fact]
    public async Task Celular_AlteracaoLocal_FicaPendenteEnvio()
    {
        await using var banco = await BancoTeste.CriarAsync(papel: PapelBanco.Celular);
        var dispositivo = Guid.NewGuid();
        banco.Contexto.DispositivoId = dispositivo;
        var instante = new DateTime(2026, 12, 1, 15, 30, 0, DateTimeKind.Utc);
        banco.Relogio.AgoraUtcFixo = instante;

        // O celular não cria categorias nem usuários: recebe-os (aplicação remota) com a versão do PC.
        var categoriaId = Guid.NewGuid();
        var usuarioId = Guid.NewGuid();
        var lancId = Guid.NewGuid();
        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            Assert.Empty(await uow.Categorias.TodasAsync());
            Assert.Empty(await uow.Usuarios.TodosAsync());
            uow.AplicandoRemoto = true;
            uow.Usuarios.Adicionar(new Usuario { Id = usuarioId, Nome = "Ana", Versao = 3 });
            uow.Categorias.Adicionar(new Categoria { Id = categoriaId, Nome = "Casa", Cor = "#112233", Tipo = TipoLancamento.Despesa, Versao = 4 });
            uow.Lancamentos.Adicionar(new Lancamento
            {
                Id = lancId, UsuarioId = usuarioId, CategoriaId = categoriaId, Descricao = "Luz", Valor = 50m,
                DataVencimento = new DateOnly(2026, 12, 20), Tipo = TipoLancamento.Despesa, Versao = 5
            });
            await uow.SalvarAsync();
        }
        var recebido = await LerAsync(banco, lancId);
        Assert.Equal(5, recebido.Versao);
        Assert.False(recebido.PendenteEnvio);

        await new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica)).DarBaixaAsync(lancId, Hoje, 50m);

        var l = await LerAsync(banco, lancId);
        Assert.True(l.PendenteEnvio);
        Assert.Equal(5, l.Versao);
        Assert.Equal(instante, l.AlteradoEm);
        Assert.Equal(dispositivo, l.AlteradoPorDispositivo);
        await using var uow2 = await banco.Fabrica.CriarAsync();
        Assert.Null(await uow2.Configuracoes.ObterAsync("Sync.UltimaVersao"));
    }

    [Fact]
    public async Task EditarGerada_DesmarcaGerado()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var svc = new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica));
        var primeiro = await svc.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Aluguel", 1000m, await CategoriaDespesaAsync(banco), new DateOnly(2026, 12, 10), TipoRepeticao.FixoMensal));
        var recId = (await svc.ObterAsync(primeiro))!.RecorrenciaId!.Value;
        Assert.True((await LerAsync(banco, primeiro)).Gerado);

        await new EdicaoService(banco.Fabrica).EditarAsync(primeiro,
            new AlteracaoLancamento("Aluguel", 1100m, (await LerAsync(banco, primeiro)).CategoriaId, new DateOnly(2026, 12, 10), null),
            EscopoAlteracao.SoEste);

        Assert.False((await LerAsync(banco, primeiro)).Gerado);
        await using var uow = await banco.Fabrica.CriarAsync();
        var outros = (await uow.Lancamentos.DaRecorrenciaAsync(recId)).Where(l => l.Id != primeiro).ToList();
        Assert.All(outros, l => Assert.True(l.Gerado));
    }

    [Fact]
    public async Task AplicandoRemoto_PreservaCarimbosRecebidos()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var categoriaId = await CategoriaDespesaAsync(banco);
        Guid usuarioId;
        await using (var u = await banco.Fabrica.CriarAsync())
            usuarioId = (await u.Usuarios.TodosAsync()).First().Id;

        var id = Guid.NewGuid();
        var alteradoEm = new DateTime(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
        var dispositivo = Guid.NewGuid();
        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            uow.AplicandoRemoto = true;
            uow.Lancamentos.Adicionar(new Lancamento
            {
                Id = id, UsuarioId = usuarioId, CategoriaId = categoriaId, Descricao = "Remoto", Valor = 10m,
                DataVencimento = new DateOnly(2026, 12, 5), Tipo = TipoLancamento.Despesa,
                AlteradoEm = alteradoEm, AlteradoPorDispositivo = dispositivo, Gerado = true,
                Intencao = IntencaoAlteracao.EdicaoEmLote
            });
            await uow.SalvarAsync();
        }

        var l = await LerAsync(banco, id);
        Assert.Equal(alteradoEm, l.AlteradoEm);
        Assert.Equal(dispositivo, l.AlteradoPorDispositivo);
        Assert.True(l.Gerado);
        Assert.False(l.PendenteEnvio);
        Assert.Equal(IntencaoAlteracao.EdicaoEmLote, l.Intencao);
        Assert.True(l.Versao > 0); // no PC a versão é sempre atribuída

        // Alteração remota de um item existente também preserva os carimbos (inclusive Gerado).
        var novoInstante = alteradoEm.AddHours(1);
        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            uow.AplicandoRemoto = true;
            var existente = (await uow.Lancamentos.ObterAsync(id))!;
            existente.Descricao = "Remoto 2";
            existente.AlteradoEm = novoInstante;
            await uow.SalvarAsync();
        }
        var depois = await LerAsync(banco, id);
        Assert.Equal(novoInstante, depois.AlteradoEm);
        Assert.Equal(dispositivo, depois.AlteradoPorDispositivo);
        Assert.True(depois.Gerado);
        Assert.True(depois.Versao > l.Versao);
    }

    [Fact]
    public async Task Pc_MudarSoGeradoAteDaRegra_NaoContaComoAlteracao()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var svc = new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica));
        var primeiro = await svc.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Aluguel", 1000m, await CategoriaDespesaAsync(banco), new DateOnly(2026, 12, 10), TipoRepeticao.FixoMensal));
        var recId = (await svc.ObterAsync(primeiro))!.RecorrenciaId!.Value;
        Recorrencia antes;
        await using (var uow = await banco.Fabrica.CriarAsync())
            antes = (await uow.Recorrencias.ObterAsync(recId))!;

        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            var r = (await uow.Recorrencias.ObterAsync(recId))!;
            r.GeradoAte = null;
            await uow.SalvarAsync();
        }

        await using var uow2 = await banco.Fabrica.CriarAsync();
        var depois = (await uow2.Recorrencias.ObterAsync(recId))!;
        Assert.Null(depois.GeradoAte);
        Assert.Equal(antes.Versao, depois.Versao);
    }

    [Fact]
    public async Task Pc_Seed_NaoDeixaNenhumRegistroComVersaoZero()
    {
        await using var banco = await BancoTeste.CriarAsync();

        await using var uow = await banco.Fabrica.CriarAsync();
        var categorias = await uow.Categorias.TodasAsync();
        var usuarios = await uow.Usuarios.TodosAsync();
        Assert.Equal(13, categorias.Count);
        Assert.All(categorias, c => Assert.True(c.Versao > 0));
        Assert.All(usuarios, u => Assert.True(u.Versao > 0));
        var maior = categorias.Select(c => c.Versao).Concat(usuarios.Select(u => u.Versao)).Max();
        Assert.Equal(maior.ToString(), await uow.Configuracoes.ObterAsync("Sync.UltimaVersao"));
    }

    [Fact]
    public async Task Pc_GravacoesConcorrentes_NuncaRepetemVersao()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var categoriaId = await CategoriaDespesaAsync(banco);
        Guid usuarioId;
        await using (var u = await banco.Fabrica.CriarAsync())
            usuarioId = (await u.Usuarios.TodosAsync()).First().Id;

        var ids = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid()).ToList();
        await Task.WhenAll(ids.Select(async id =>
        {
            await using var uow = await banco.Fabrica.CriarAsync();
            uow.Lancamentos.Adicionar(new Lancamento
            {
                Id = id, UsuarioId = usuarioId, CategoriaId = categoriaId, Descricao = "C", Valor = 1m,
                DataVencimento = new DateOnly(2026, 12, 5), Tipo = TipoLancamento.Despesa
            });
            await uow.SalvarAsync();
        }));

        await using var uow2 = await banco.Fabrica.CriarAsync();
        var versoes = (await uow2.Lancamentos.AlteradosDesdeAsync(0)).Where(l => ids.Contains(l.Id)).Select(l => l.Versao).ToList();
        Assert.Equal(20, versoes.Count);
        Assert.Equal(20, versoes.Distinct().Count());
        Assert.Equal(versoes.Max().ToString(), await uow2.Configuracoes.ObterAsync("Sync.UltimaVersao"));
    }

    [Fact]
    public async Task CategoriaExcluida_NaoEscondeSeusLancamentos()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var id = await CriarUnicoAsync(banco);
        var catId = (await LerAsync(banco, id)).CategoriaId;
        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            var cat = (await uow.Categorias.ObterAsync(catId))!;
            uow.Categorias.Remover(cat);
            await uow.SalvarAsync();
        }

        await using var uow2 = await banco.Fabrica.CriarAsync();
        var itens = await uow2.Lancamentos.DoPeriodoAsync(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        var item = Assert.Single(itens);
        Assert.NotNull(item.Categoria);
        Assert.True(item.Categoria!.Excluido);
        Assert.DoesNotContain(await uow2.Categorias.TodasAsync(), c => c.Id == catId);
        Assert.Null(await uow2.Categorias.ObterAsync(catId));
        Assert.NotNull(await uow2.Categorias.ObterIncluindoExcluidosAsync(catId));
    }
}
