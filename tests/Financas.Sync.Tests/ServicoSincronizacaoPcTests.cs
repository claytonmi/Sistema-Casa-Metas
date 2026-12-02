using Financas.Application.Lancamentos;
using Financas.Application.Recorrencias;
using Financas.Application.Sincronizacao;
using Financas.Application.Tests.Infra;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Domain.Regras;
using Financas.Infrastructure;
using Financas.Infrastructure.Sincronizacao;
using Financas.Sync.Contratos;

namespace Financas.Sync.Tests;

public class ServicoSincronizacaoPcTests
{
    /// <summary>O relógio do banco de teste marca 2026-12-01 12:00 UTC; o celular grava um pouco depois.</summary>
    private static readonly DateTime AgoraCelular = new(2026, 12, 1, 12, 30, 0, DateTimeKind.Utc);

    private static ServicoSincronizacaoPc Servico(BancoTeste banco) => new(banco.Fabrica, banco.Relogio, new ArquivoEpoca(banco.Caminho));

    private static async Task<Guid> DispositivoAsync(BancoTeste banco, bool revogado = false)
    {
        await using var uow = await banco.Fabrica.CriarAsync();
        var usuario = (await uow.Usuarios.TodosAsync()).First();
        var d = new Dispositivo { Id = Guid.NewGuid(), UsuarioId = usuario.Id, Nome = "Celular", VinculadoEm = banco.Relogio.AgoraUtc, Revogado = revogado };
        uow.Dispositivos.Adicionar(d);
        await uow.SalvarAsync();
        return d.Id;
    }

    private static async Task<(Guid Categoria, Guid Usuario)> BasicosAsync(BancoTeste banco)
    {
        await using var uow = await banco.Fabrica.CriarAsync();
        return ((await uow.Categorias.TodasAsync()).First(c => c.Tipo == TipoLancamento.Despesa).Id,
            (await uow.Usuarios.TodosAsync()).First().Id);
    }

    private static async Task<Guid> EpocaAsync(BancoTeste banco)
    {
        await using var uow = await banco.Fabrica.CriarAsync();
        return Guid.Parse((await uow.Configuracoes.ObterAsync(EpocaBanco.Chave))!);
    }

    private static async Task<long> UltimaVersaoAsync(BancoTeste banco)
    {
        await using var uow = await banco.Fabrica.CriarAsync();
        return long.Parse((await uow.Configuracoes.ObterAsync(CarimboSincronizacaoInterceptor.ChaveUltimaVersao))!);
    }

    private static async Task<Lancamento?> LerAsync(BancoTeste banco, Guid id)
    {
        await using var uow = await banco.Fabrica.CriarAsync();
        return await uow.Lancamentos.ObterIncluindoExcluidosAsync(id);
    }

    private static Lancamento LancCelular(Guid dispositivo, Guid categoria, Guid usuario, DateOnly venc, string descricao = "Feira") => new()
    {
        Id = Guid.NewGuid(),
        Tipo = TipoLancamento.Despesa,
        Descricao = descricao,
        Valor = 87.35m,
        CategoriaId = categoria,
        UsuarioId = usuario,
        DataVencimento = venc,
        Status = StatusLancamento.Pendente,
        AlteradoEm = AgoraCelular,
        AlteradoPorDispositivo = dispositivo
    };

    private static PedidoSync Pedido(Guid dispositivo, Guid epoca, long cursor, params EntidadeSincronizavel[] alteracoes) =>
        new(Protocolo.Versao, dispositivo, epoca, cursor, AgoraCelular, alteracoes.Select(ConversorRegistros.ParaDto).ToList());

    [Fact]
    public async Task Processar_InsereNovoEDevolveCursor()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, usu) = await BasicosAsync(banco);
        var cursor = await UltimaVersaoAsync(banco);
        var novo = LancCelular(disp, cat, usu, new DateOnly(2026, 12, 5));

        var r = await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), cursor, novo));

        var gravado = await LerAsync(banco, novo.Id);
        Assert.NotNull(gravado);
        Assert.Equal(87.35m, gravado.Valor);
        Assert.Equal(AgoraCelular, gravado.AlteradoEm);
        Assert.Equal(disp, gravado.AlteradoPorDispositivo);
        Assert.False(gravado.PendenteEnvio);
        Assert.True(gravado.Versao > cursor);

        Assert.Equal(await UltimaVersaoAsync(banco), r.NovoCursor);
        Assert.Equal(await EpocaAsync(banco), r.Epoca);
        Assert.Equal(banco.Relogio.AgoraUtc, r.AgoraPcUtc);
        var reg = Assert.Single(r.Registros);
        Assert.Equal(novo.Id, reg.Id);
        Assert.Equal(gravado.Versao, reg.Versao);
        Assert.Null(r.VersaoAppDisponivel);
        Assert.Null(r.TokenDownloadApp);

        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Equal(banco.Relogio.AgoraUtc, (await uow.Dispositivos.ObterAsync(disp))!.UltimaSincronizacao);
    }

    [Fact]
    public async Task Processar_CategoriaEUsuarioAusentesUsadosPeloLancamento_SaoInseridosSemSobrescreverExistentes()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (catExistente, usu) = await BasicosAsync(banco);
        string nomeExistente;
        await using (var uow = await banco.Fabrica.CriarAsync()) nomeExistente = (await uow.Categorias.ObterAsync(catExistente))!.Nome;

        var nova = new Categoria { Id = Guid.NewGuid(), Nome = "Pets", Tipo = TipoLancamento.Despesa, Cor = "#123456", AlteradoEm = AgoraCelular };
        var caio = new Usuario { Id = Guid.NewGuid(), Nome = "Caio", AlteradoEm = AgoraCelular };
        var alterada = new Categoria { Id = catExistente, Nome = "Hackeada", Tipo = TipoLancamento.Despesa, Cor = "#000000", AlteradoEm = AgoraCelular.AddDays(1) };
        var comNovas = LancCelular(disp, nova.Id, caio.Id, new DateOnly(2026, 12, 5), "Ração");
        var comExistente = LancCelular(disp, catExistente, usu, new DateOnly(2026, 12, 5), "Feira");
        // Categoria nova que nenhum registro do lote usa: continua ignorada.
        var solta = new Categoria { Id = Guid.NewGuid(), Nome = "Solta", Tipo = TipoLancamento.Despesa, Cor = "#000000", AlteradoEm = AgoraCelular };

        await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco),
            nova, caio, alterada, solta, comNovas, comExistente));

        await using var leitura = await banco.Fabrica.CriarAsync();
        var cat = await leitura.Categorias.ObterAsync(nova.Id);
        Assert.Equal(("Pets", "#123456"), (cat!.Nome, cat.Cor));
        Assert.True(cat.Versao > 0);
        Assert.Equal("Caio", (await leitura.Usuarios.ObterAsync(caio.Id))!.Nome);
        Assert.Equal(nomeExistente, (await leitura.Categorias.ObterAsync(catExistente))!.Nome);
        Assert.Null(await leitura.Categorias.ObterIncluindoExcluidosAsync(solta.Id));
        Assert.NotNull(await LerAsync(banco, comNovas.Id));
        Assert.NotNull(await LerAsync(banco, comExistente.Id));
    }

    [Fact]
    public async Task Processar_IgnoraCategoriaVindaDoCelular()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        Categoria existente;
        await using (var uow = await banco.Fabrica.CriarAsync()) existente = (await uow.Categorias.TodasAsync()).First();
        var cursor = await UltimaVersaoAsync(banco);

        var alterada = new Categoria { Id = existente.Id, Nome = "Hackeada", Tipo = existente.Tipo, Cor = "#000000", AlteradoEm = AgoraCelular, AlteradoPorDispositivo = disp };
        var nova = new Categoria { Id = Guid.NewGuid(), Nome = "Nova do celular", Tipo = TipoLancamento.Despesa, Cor = "#000000", AlteradoEm = AgoraCelular };
        var usuarioNovo = new Usuario { Id = Guid.NewGuid(), Nome = "Intruso", AlteradoEm = AgoraCelular };

        var r = await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), cursor, alterada, nova, usuarioNovo));

        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            var lida = await uow.Categorias.ObterIncluindoExcluidosAsync(existente.Id);
            Assert.Equal(existente.Nome, lida!.Nome);
            Assert.Equal(existente.Versao, lida.Versao);
            Assert.Null(await uow.Categorias.ObterIncluindoExcluidosAsync(nova.Id));
            Assert.Null(await uow.Usuarios.ObterIncluindoExcluidosAsync(usuarioNovo.Id));
        }
        // A resposta traz o estado do PC para o Id recebido, para o celular voltar ao valor certo.
        var reg = Assert.Single(r.Registros);
        Assert.Equal(existente.Id, reg.Id);
        Assert.Equal(existente.Nome, reg.Dados.GetProperty("Nome").GetString());
    }

    [Fact]
    public async Task CategoriaDesativada_LancamentoDoCelularEAceito()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (_, usu) = await BasicosAsync(banco);
        Guid desativada, excluida;
        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            var despesas = (await uow.Categorias.TodasAsync()).Where(c => c.Tipo == TipoLancamento.Despesa).ToList();
            despesas[0].Ativa = false;
            despesas[1].Excluido = true;
            (desativada, excluida) = (despesas[0].Id, despesas[1].Id);
            await uow.SalvarAsync();
        }
        var a = LancCelular(disp, desativada, usu, new DateOnly(2026, 12, 5));
        var b = LancCelular(disp, excluida, usu, new DateOnly(2026, 12, 6));

        await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco), a, b));

        Assert.Equal(desativada, (await LerAsync(banco, a.Id))!.CategoriaId);
        Assert.Equal(excluida, (await LerAsync(banco, b.Id))!.CategoriaId);
    }

    [Fact]
    public async Task Processar_RegraEncerrada_LimpaOcorrenciasGeradasExcedentes()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, usu) = await BasicosAsync(banco);

        // Regra criada no PC e encerrada em 2027-03-10 (DataFim = 2027-03-09): o PC já excluiu as suas pendentes.
        var lancs = new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica));
        var primeiro = await lancs.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Luz", 100m, cat, new DateOnly(2026, 12, 10), TipoRepeticao.FixoMensal));
        var recId = (await LerAsync(banco, primeiro))!.RecorrenciaId!.Value;
        await new EdicaoService(banco.Fabrica).EncerrarRepeticaoAsync(recId, new DateOnly(2027, 3, 10));

        // O celular, que não sabia do encerramento, gerou além da janela do PC, pagou uma e editou outra.
        Lancamento Ocorrencia(DateOnly venc, bool gerado) => new()
        {
            Id = IdDeterministico.Ocorrencia(recId, venc), Tipo = TipoLancamento.Despesa, Descricao = "Luz", Valor = 100m,
            CategoriaId = cat, UsuarioId = usu, DataVencimento = venc, Status = StatusLancamento.Pendente,
            RecorrenciaId = recId, Gerado = gerado, AlteradoEm = AgoraCelular, AlteradoPorDispositivo = disp
        };
        var geradaFora = Ocorrencia(new DateOnly(2027, 12, 10), gerado: true);
        var paga = Ocorrencia(new DateOnly(2028, 1, 10), gerado: false);
        paga.Status = StatusLancamento.Pago;
        paga.DataPagamento = new DateOnly(2026, 12, 1);
        paga.ValorPago = 100m;
        var editada = Ocorrencia(new DateOnly(2028, 2, 10), gerado: false);
        editada.Valor = 120m;
        var geradaDentro = Ocorrencia(new DateOnly(2027, 2, 10), gerado: true); // já existe no PC: não vence
        var cursor = await UltimaVersaoAsync(banco);

        var r = await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), cursor, geradaFora, paga, editada, geradaDentro));

        var limpa = (await LerAsync(banco, geradaFora.Id))!;
        Assert.True(limpa.Excluido);
        // A exclusão da limpeza é uma ação do PC: carimbada agora, não gerada, em lote — vence a cópia gerada nos celulares.
        Assert.Equal(banco.Relogio.AgoraUtc, limpa.AlteradoEm);
        Assert.False(limpa.Gerado);
        Assert.Equal(IntencaoAlteracao.ExclusaoEmLote, limpa.Intencao);
        Assert.Contains(r.Registros, x => x.Id == geradaFora.Id && x.Excluido);

        Assert.False((await LerAsync(banco, paga.Id))!.Excluido);
        Assert.Equal(StatusLancamento.Pago, (await LerAsync(banco, paga.Id))!.Status);
        Assert.False((await LerAsync(banco, editada.Id))!.Excluido);
        var dentro = (await LerAsync(banco, geradaDentro.Id))!;
        Assert.False(dentro.Excluido);
        Assert.NotEqual(disp, dentro.AlteradoPorDispositivo);
    }

    [Fact]
    public async Task Processar_RegraExcluida_LimpaGeradasPendentesDoPc()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, _) = await BasicosAsync(banco);
        var lancs = new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica));
        var primeiro = await lancs.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Luz", 100m, cat, new DateOnly(2026, 12, 10), TipoRepeticao.FixoMensal));
        var recId = (await LerAsync(banco, primeiro))!.RecorrenciaId!.Value;

        // O celular excluiu a regra (só a regra chegou; as ocorrências pendentes do PC ficam órfãs).
        Recorrencia rec;
        await using (var uow = await banco.Fabrica.CriarAsync()) rec = (await uow.Recorrencias.ObterAsync(recId))!;
        rec.Excluido = true;
        rec.Intencao = IntencaoAlteracao.ExclusaoEmLote;
        rec.AlteradoEm = AgoraCelular;
        rec.AlteradoPorDispositivo = disp;

        await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco), rec));

        await using var uow2 = await banco.Fabrica.CriarAsync();
        Assert.Empty(await uow2.Lancamentos.DaRecorrenciaAsync(recId));
    }

    [Fact]
    public async Task Processar_DispositivoRevogado_Recusa()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var revogado = await DispositivoAsync(banco, revogado: true);
        var epoca = await EpocaAsync(banco);

        var e1 = await Assert.ThrowsAsync<ErroSyncException>(() => Servico(banco).ProcessarAsync(Pedido(revogado, epoca, 0)));
        Assert.Equal("revogado", e1.Erro.Codigo);
        var e2 = await Assert.ThrowsAsync<ErroSyncException>(() => Servico(banco).ProcessarAsync(Pedido(Guid.NewGuid(), epoca, 0)));
        Assert.Equal("revogado", e2.Erro.Codigo);
    }

    [Fact]
    public async Task Processar_ProtocoloDiferente_Recusa()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var p = Pedido(disp, await EpocaAsync(banco), 0) with { VersaoProtocolo = Protocolo.Versao + 1 };

        var e = await Assert.ThrowsAsync<ErroSyncException>(() => Servico(banco).ProcessarAsync(p));
        Assert.Equal("protocolo", e.Erro.Codigo);
    }

    [Fact]
    public async Task Processar_EpocaDiferente_DevolveTudo()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, _) = await BasicosAsync(banco);
        var lancs = new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica));
        var id = await lancs.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Velho", 10m, cat, new DateOnly(2026, 12, 3), TipoRepeticao.Unico));
        await new EdicaoService(banco.Fabrica).ExcluirAsync(id, EscopoAlteracao.SoEste);

        int total;
        await using (var uow = await banco.Fabrica.CriarAsync())
            total = (await uow.Categorias.AlteradosDesdeAsync(-1)).Count + (await uow.Usuarios.AlteradosDesdeAsync(-1)).Count
                + (await uow.Recorrencias.AlteradosDesdeAsync(-1)).Count + (await uow.Lancamentos.AlteradosDesdeAsync(-1)).Count;

        // Primeira sincronização (época vazia) com um cursor qualquer: vem tudo, inclusive o excluído.
        var r = await Servico(banco).ProcessarAsync(Pedido(disp, Guid.Empty, 999_999));
        Assert.Equal(total, r.Registros.Count);
        Assert.Contains(r.Registros, x => x.Id == id && x.Excluido);
        Assert.Contains(r.Registros, x => x.Tipo == "Categoria");
        Assert.Contains(r.Registros, x => x.Tipo == "Usuario");
        Assert.Equal(r.Registros.Count, r.Registros.Select(x => (x.Tipo, x.Id)).Distinct().Count());
        Assert.Equal(await EpocaAsync(banco), r.Epoca);

        // Época de outro banco: também tudo.
        var r2 = await Servico(banco).ProcessarAsync(Pedido(disp, Guid.NewGuid(), r.NovoCursor));
        Assert.Equal(total, r2.Registros.Count);
    }

    [Fact]
    public async Task Processar_AlteracaoRecusada_DevolveEstadoAtualDoPc()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, _) = await BasicosAsync(banco);
        var lancs = new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica));
        var id = await lancs.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Conta", 100m, cat, new DateOnly(2026, 12, 10), TipoRepeticao.Unico));
        var base_ = (await LerAsync(banco, id))!;
        await lancs.DarBaixaAsync(id, new DateOnly(2026, 12, 1), 100m);
        var pago = (await LerAsync(banco, id))!;

        // O celular, baseado na versão pendente, mudou o item numa edição em lote mais recente.
        var doCelular = (await LerAsync(banco, id))!;
        doCelular.Status = StatusLancamento.Pendente;
        doCelular.DataPagamento = null;
        doCelular.ValorPago = null;
        doCelular.Valor = 150m;
        doCelular.Versao = base_.Versao;
        doCelular.Intencao = IntencaoAlteracao.EdicaoEmLote;
        doCelular.AlteradoEm = AgoraCelular;
        doCelular.AlteradoPorDispositivo = disp;
        var cursor = await UltimaVersaoAsync(banco);

        var r = await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), cursor, doCelular));

        var atual = (await LerAsync(banco, id))!;
        Assert.Equal(StatusLancamento.Pago, atual.Status);
        Assert.Equal(100m, atual.Valor);
        Assert.Equal(pago.Versao, atual.Versao);
        var reg = Assert.Single(r.Registros);
        Assert.Equal(id, reg.Id);
        Assert.Equal(pago.Versao, reg.Versao);
        Assert.Equal("Pago", reg.Dados.GetProperty("Status").GetString());
    }

    [Fact]
    public async Task Processar_EstornoDoCelular_BaseadoNoPagamento_EAplicado()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, _) = await BasicosAsync(banco);
        var lancs = new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica));
        var id = await lancs.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Conta", 100m, cat, new DateOnly(2026, 12, 10), TipoRepeticao.Unico));
        await lancs.DarBaixaAsync(id, new DateOnly(2026, 12, 1), 100m);

        var doCelular = (await LerAsync(banco, id))!; // Versao = VersaoPagamento
        doCelular.Status = StatusLancamento.Pendente;
        doCelular.DataPagamento = null;
        doCelular.ValorPago = null;
        doCelular.Intencao = IntencaoAlteracao.Estorno;
        doCelular.AlteradoEm = AgoraCelular;
        doCelular.AlteradoPorDispositivo = disp;

        await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco), doCelular));

        var atual = (await LerAsync(banco, id))!;
        Assert.Equal(StatusLancamento.Pendente, atual.Status);
        Assert.Equal(IntencaoAlteracao.Estorno, atual.Intencao);
    }

    [Fact]
    public async Task Processar_PagamentoDoCelular_GravaVersaoPagamentoDoPc()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, usu) = await BasicosAsync(banco);
        var novo = LancCelular(disp, cat, usu, new DateOnly(2026, 12, 5));
        novo.Status = StatusLancamento.Pago;
        novo.DataPagamento = new DateOnly(2026, 12, 1);
        novo.ValorPago = 87.35m;
        novo.VersaoPagamento = 123456; // valor do celular não vale no PC

        await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco), novo));

        var gravado = (await LerAsync(banco, novo.Id))!;
        Assert.Equal(gravado.Versao, gravado.VersaoPagamento);
    }

    [Fact]
    public async Task Processar_EdicaoDoCelularEmItemPago_MantemVersaoPagamentoDoPc()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, _) = await BasicosAsync(banco);
        var lancs = new LancamentoService(banco.Fabrica, banco.Relogio, UsuarioAtualTeste.Criar(banco.Fabrica));
        var id = await lancs.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Conta", 100m, cat, new DateOnly(2026, 12, 10), TipoRepeticao.Unico));
        await lancs.DarBaixaAsync(id, new DateOnly(2026, 12, 1), 100m);
        var pago = (await LerAsync(banco, id))!;

        var doCelular = (await LerAsync(banco, id))!;
        doCelular.Observacao = "nota do celular";
        doCelular.VersaoPagamento = 0;
        doCelular.AlteradoEm = AgoraCelular;
        doCelular.AlteradoPorDispositivo = disp;

        await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco), doCelular));

        var atual = (await LerAsync(banco, id))!;
        Assert.Equal("nota do celular", atual.Observacao);
        Assert.True(atual.Versao > pago.Versao);
        Assert.Equal(pago.VersaoPagamento, atual.VersaoPagamento);
    }

    [Fact]
    public async Task Processar_LancamentoAntesDaRegraNoLote_AplicaRegraPrimeiro()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, usu) = await BasicosAsync(banco);
        var rec = new Recorrencia
        {
            Id = Guid.NewGuid(), Tipo = TipoRecorrencia.Parcelado, TipoLancamento = TipoLancamento.Despesa, Descricao = "TV",
            Valor = 50m, CategoriaId = cat, UsuarioId = usu, DataInicio = new DateOnly(2026, 12, 5), DiaVencimento = 5,
            DataFim = new DateOnly(2027, 1, 5), TotalParcelas = 2, AlteradoEm = AgoraCelular, AlteradoPorDispositivo = disp
        };
        var p1 = LancCelular(disp, cat, usu, new DateOnly(2026, 12, 5), "TV");
        p1.Id = IdDeterministico.Parcela(rec.Id, 1);
        p1.RecorrenciaId = rec.Id;
        p1.NumeroParcela = 1;
        p1.Gerado = true;

        await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco), p1, rec));

        Assert.NotNull(await LerAsync(banco, p1.Id));
        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.NotNull(await uow.Recorrencias.ObterAsync(rec.Id));
    }

    [Fact]
    public async Task Processar_ReferenciaInexistente_RecusaSoORegistro()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, usu) = await BasicosAsync(banco);
        var semCategoria = LancCelular(disp, Guid.NewGuid(), usu, new DateOnly(2026, 12, 5), "Sem categoria");
        var semRegra = LancCelular(disp, cat, usu, new DateOnly(2026, 12, 5), "Sem regra");
        semRegra.RecorrenciaId = Guid.NewGuid();
        var semUsuario = LancCelular(disp, cat, Guid.NewGuid(), new DateOnly(2026, 12, 5), "Sem usuário");
        var bom = LancCelular(disp, cat, usu, new DateOnly(2026, 12, 6), "Bom");

        var r = await Servico(banco).ProcessarAsync(
            Pedido(disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco), semCategoria, semRegra, semUsuario, bom));

        Assert.Null(await LerAsync(banco, semCategoria.Id));
        Assert.Null(await LerAsync(banco, semRegra.Id));
        Assert.Null(await LerAsync(banco, semUsuario.Id));
        Assert.NotNull(await LerAsync(banco, bom.Id));
        Assert.Equal(bom.Id, Assert.Single(r.Registros).Id);
    }

    [Fact]
    public async Task FixoMensalDoCelular_MescladoNoPc_CompletarJanelaNaoDuplica()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, usu) = await BasicosAsync(banco);
        var rec = new Recorrencia
        {
            Id = Guid.NewGuid(), Tipo = TipoRecorrencia.FixoMensal, TipoLancamento = TipoLancamento.Despesa, Descricao = "Internet",
            Valor = 99.9m, CategoriaId = cat, UsuarioId = usu, DataInicio = new DateOnly(2026, 12, 15), DiaVencimento = 15,
            AlteradoEm = AgoraCelular, AlteradoPorDispositivo = disp
        };
        var ocorrencias = GeradorOcorrencias.GerarFixoMensal(rec, new DateOnly(2026, 12, 1)).ToList();
        Assert.NotNull(rec.GeradoAte); // controle local do celular: não viaja
        foreach (var o in ocorrencias) { o.AlteradoEm = AgoraCelular; o.AlteradoPorDispositivo = disp; }

        await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco),
            [rec, .. ocorrencias]));

        await using (var uow = await banco.Fabrica.CriarAsync())
            Assert.Null((await uow.Recorrencias.ObterAsync(rec.Id))!.GeradoAte);

        var criadas = await new RecorrenciaService(banco.Fabrica, banco.Relogio).CompletarJanelaAsync();
        Assert.Equal(0, criadas);
        await using var uow2 = await banco.Fabrica.CriarAsync();
        Assert.Equal(ocorrencias.Count, (await uow2.Lancamentos.DaRecorrenciaAsync(rec.Id)).Count);
    }

    private static (Guid? Epoca, long Cursor) LerArquivo(BancoTeste banco) => new ArquivoEpoca(banco.Caminho).Ler();

    private static Task ReinicializarAsync(BancoTeste banco) =>
        new DbInicializador(banco.Caminho, PapelBanco.Pc, banco.Relogio).InicializarAsync();

    [Fact]
    public async Task EpocaBanco_ReabrirSemMudanca_MantemEpoca()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var e1 = await EpocaAsync(banco);
        Assert.NotEqual(Guid.Empty, e1);
        Assert.Equal(e1, LerArquivo(banco).Epoca);

        await ReinicializarAsync(banco);
        Assert.Equal(e1, await EpocaAsync(banco));
    }

    [Fact]
    public async Task EpocaBanco_BancoRestauradoDeBackup_GeraNovaEpoca()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, usu) = await BasicosAsync(banco);
        var e1 = await EpocaAsync(banco);
        var backup = Path.Combine(banco.Pasta, "backup.db");
        File.Copy(banco.Caminho, backup);

        // Depois do backup o celular sincroniza: o PC grava o lançamento e entrega um cursor maior.
        var r1 = await Servico(banco).ProcessarAsync(
            Pedido(disp, e1, await UltimaVersaoAsync(banco), LancCelular(disp, cat, usu, new DateOnly(2026, 12, 5))));
        Assert.Equal(e1, r1.Epoca);
        Assert.Equal((e1, r1.NovoCursor), LerArquivo(banco));

        // O backup (mesma época!) volta por cima do banco, sem nenhum outro passo.
        File.Copy(backup, banco.Caminho, overwrite: true);
        Assert.True(await UltimaVersaoAsync(banco) < r1.NovoCursor);
        await ReinicializarAsync(banco);

        var e2 = await EpocaAsync(banco);
        Assert.NotEqual(e1, e2);
        Assert.Equal((e2, await UltimaVersaoAsync(banco)), LerArquivo(banco));

        // Próxima sincronização do mesmo celular: carga completa na época nova.
        var r2 = await Servico(banco).ProcessarAsync(Pedido(disp, e1, r1.NovoCursor));
        Assert.Equal(e2, r2.Epoca);
        Assert.Contains(r2.Registros, x => x.Tipo == "Categoria");
        Assert.Contains(r2.Registros, x => x.Tipo == "Usuario");
    }

    [Fact]
    public async Task EpocaBanco_SemArquivo_TrocaDePc_GeraNovaEpoca()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var e1 = await EpocaAsync(banco);

        File.Delete(banco.Caminho + ".epoca");
        await ReinicializarAsync(banco);

        var e2 = await EpocaAsync(banco);
        Assert.NotEqual(e1, e2);
        Assert.Equal(e2, LerArquivo(banco).Epoca);
    }

    [Fact]
    public async Task EpocaBanco_ArquivoDeUmaLinha_ContinuaValendo()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var e1 = await EpocaAsync(banco);
        File.WriteAllText(banco.Caminho + ".epoca", e1.ToString());

        Assert.Equal((e1, 0L), LerArquivo(banco));
        await ReinicializarAsync(banco);
        Assert.Equal(e1, await EpocaAsync(banco));
    }

    [Fact]
    public async Task Processar_CursorAlemDoPc_GiraEpocaEDevolveTudo()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, usu) = await BasicosAsync(banco);
        var e1 = await EpocaAsync(banco);
        var ultima = await UltimaVersaoAsync(banco);
        File.WriteAllText(banco.Caminho + ".epoca", e1.ToString()); // sem a marca de cursor: só a opção (a) atua

        // O celular já viu versões que o PC não tem mais (e manda uma alteração, que avança o contador).
        var novo = LancCelular(disp, cat, usu, new DateOnly(2026, 12, 5));
        var r = await Servico(banco).ProcessarAsync(Pedido(disp, e1, ultima + 1, novo));

        var e2 = await EpocaAsync(banco);
        Assert.NotEqual(e1, e2);
        Assert.Equal(e2, r.Epoca);
        Assert.Contains(r.Registros, x => x.Tipo == "Categoria");
        Assert.Contains(r.Registros, x => x.Id == novo.Id);
        Assert.NotNull(await LerAsync(banco, novo.Id));
        Assert.Equal((e2, r.NovoCursor), LerArquivo(banco));
    }

    [Fact]
    public async Task Processar_CursorIgualAoPc_NaoGiraEpoca()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var e1 = await EpocaAsync(banco);

        var r = await Servico(banco).ProcessarAsync(Pedido(disp, e1, await UltimaVersaoAsync(banco)));

        Assert.Equal(e1, r.Epoca);
        Assert.Empty(r.Registros);
        Assert.Equal((e1, r.NovoCursor), LerArquivo(banco));
    }

    [Fact]
    public async Task Processar_CarimboComFuso_GravaInstanteUtc()
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, usu) = await BasicosAsync(banco);
        var dto = ConversorRegistros.ParaDto(LancCelular(disp, cat, usu, new DateOnly(2026, 12, 5))) with
        {
            // Como o System.Text.Json lê "2026-12-01T09:30:00-03:00": Kind = Local.
            AlteradoEm = System.Text.Json.JsonSerializer.Deserialize<DateTime>("\"2026-12-01T09:30:00-03:00\"")
        };
        var p = new PedidoSync(Protocolo.Versao, disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco), AgoraCelular, [dto]);

        var r = await Servico(banco).ProcessarAsync(p);

        var esperado = new DateTime(2026, 12, 1, 12, 30, 0, DateTimeKind.Utc);
        Assert.Equal(esperado, (await LerAsync(banco, dto.Id))!.AlteradoEm);
        var devolvido = Assert.Single(r.Registros).AlteradoEm;
        Assert.Equal(DateTimeKind.Utc, devolvido.Kind);
        Assert.Equal(esperado, devolvido);
    }

    [Fact]
    public async Task EpocaBanco_Celular_NaoCriaEpoca()
    {
        await using var banco = await BancoTeste.CriarAsync(papel: PapelBanco.Celular);
        Assert.False(File.Exists(banco.Caminho + ".epoca"));
        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Null(await uow.Configuracoes.ObterAsync(EpocaBanco.Chave));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Processar_EpocaDiferente_VersaoRecebidaNaoValeContraExclusaoExplicita(bool mesmaEpoca)
    {
        await using var banco = await BancoTeste.CriarAsync();
        var disp = await DispositivoAsync(banco);
        var (cat, usu) = await BasicosAsync(banco);
        var x = LancCelular(disp, cat, usu, new DateOnly(2026, 12, 5));
        await Servico(banco).ProcessarAsync(Pedido(disp, await EpocaAsync(banco), await UltimaVersaoAsync(banco), x));

        // O PC exclui explicitamente, depois (no relógio) do pagamento feito no celular.
        banco.Relogio.AgoraUtcFixo = AgoraCelular.AddMinutes(30);
        await new EdicaoService(banco.Fabrica).ExcluirAsync(x.Id, EscopoAlteracao.SoEste);
        var versaoExclusao = (await LerAsync(banco, x.Id))!.Versao;

        x.Status = StatusLancamento.Pago;
        x.DataPagamento = new DateOnly(2026, 12, 1);
        x.ValorPago = x.Valor;
        x.AlteradoEm = AgoraCelular.AddMinutes(15);
        // Versão alta, como a de um contador antigo de antes de o banco ser restaurado.
        var dto = ConversorRegistros.ParaDto(x) with { Versao = versaoExclusao + 1000 };
        var epoca = mesmaEpoca ? await EpocaAsync(banco) : Guid.NewGuid();
        await Servico(banco).ProcessarAsync(new PedidoSync(Protocolo.Versao, disp, epoca, 0, AgoraCelular, [dto]));

        // Na mesma época a versão vale (o celular diz ter visto a exclusão); de outra época, não vale nada.
        Assert.Equal(!mesmaEpoca, (await LerAsync(banco, x.Id))!.Excluido);
    }
}
