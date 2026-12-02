using Financas.Application.Lancamentos;
using Financas.Application.Sincronizacao.Celular;
using Financas.Application.Tests.Infra;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Tests;

/// <summary>Regras da tela Lançamentos do celular (lista, filtros, ações, escopo, somente leitura, formulário).</summary>
public class LancamentosCelularTests : IAsyncLifetime
{
    private static readonly DateOnly Hoje = new(2026, 12, 10);
    private BancoTeste _banco = null!;
    private LancamentoService _lancamentos = null!;
    private UsuarioService _usuarios = null!;
    private UsuarioVinculado _vinculado = null!;
    private RelogioFalso _relogio = null!;
    private Guid _catDespesa, _catRecebimento, _bia;

    public async Task InitializeAsync()
    {
        _banco = await BancoTeste.CriarAsync();
        _relogio = new RelogioFalso(Hoje);
        _usuarios = new UsuarioService(_banco.Fabrica);
        _bia = await _usuarios.AdicionarAsync("Bia");
        _vinculado = new UsuarioVinculado();
        _vinculado.Definir(_bia);
        _lancamentos = new LancamentoService(_banco.Fabrica, _relogio, _vinculado);
        await using var uow = await _banco.Fabrica.CriarAsync();
        var cats = await uow.Categorias.TodasAsync();
        _catDespesa = cats.First(c => c.Tipo == TipoLancamento.Despesa).Id;
        _catRecebimento = cats.First(c => c.Tipo == TipoLancamento.Recebimento).Id;
    }

    public async Task DisposeAsync() => await _banco.DisposeAsync();

    private ConsultaLancamentosCelular Consulta() => new(_lancamentos, _usuarios, _relogio, _vinculado);

    private Task<Guid> CriarAsync(string desc, DateOnly venc, TipoLancamento tipo = TipoLancamento.Despesa,
        bool pago = false, TipoRepeticao rep = TipoRepeticao.Unico, int? total = null) =>
        _lancamentos.CriarAsync(new NovoLancamento(tipo, desc, 100m,
            tipo == TipoLancamento.Despesa ? _catDespesa : _catRecebimento, venc, rep,
            TotalParcelas: total, JaPago: pago));

    private async Task CenarioAsync()
    {
        await CriarAsync("Luz novembro", new DateOnly(2026, 11, 20));                 // vencida, outro mês
        await CriarAsync("Água", new DateOnly(2026, 12, 5));                          // vencida, este mês
        await CriarAsync("Mercado", new DateOnly(2026, 12, 3), pago: true);           // paga
        await CriarAsync("Internet", new DateOnly(2026, 12, 15));                     // a vencer
        await CriarAsync("Salário", new DateOnly(2026, 12, 12), TipoLancamento.Recebimento);
        await CriarAsync("Escola", new DateOnly(2027, 1, 2));                          // a vencer, mês seguinte
        await CriarAsync("Aluguel jan", new DateOnly(2027, 1, 25));                    // fora dos 7 dias
    }

    private static string[] Nomes(ListaLancamentosCelular l) => l.Itens.Select(i => i.Descricao).OrderBy(d => d).ToArray();

    [Fact]
    public async Task Todos_mostra_so_o_mes_exibido()
    {
        await CenarioAsync();
        var l = await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Todos);
        Assert.Equal(["Internet", "Mercado", "Salário", "Água"], Nomes(l).OrderBy(n => n, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Vencidos_e_a_vencer_valem_para_qualquer_mes()
    {
        await CenarioAsync();
        // O mês exibido (março) não importa nesses filtros.
        var vencidos = await Consulta().CarregarAsync(2027, 3, FiltroLancamentos.Vencidos);
        Assert.Equal(["Luz novembro", "Água"], Nomes(vencidos).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.All(vencidos.Itens, i => Assert.Equal("Vencido", i.Situacao));

        _relogio.Hoje = new DateOnly(2026, 12, 27);
        var aVencer = await Consulta().CarregarAsync(2026, 3, FiltroLancamentos.AVencer);
        Assert.Equal(["Escola"], Nomes(aVencer));
    }

    [Fact]
    public async Task A_vencer_pega_hoje_ate_sete_dias()
    {
        await CenarioAsync();
        var aVencer = await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.AVencer);
        Assert.Equal(["Internet", "Salário"], Nomes(aVencer).OrderBy(n => n, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Despesas_e_recebimentos_filtram_o_mes_pelo_tipo()
    {
        await CenarioAsync();
        var despesas = await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Despesas);
        Assert.Equal(["Internet", "Mercado", "Água"], Nomes(despesas).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        var recebimentos = await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Recebimentos);
        Assert.Equal(["Salário"], Nomes(recebimentos));
    }

    [Fact]
    public async Task Item_mostra_quem_lancou_e_textos_formatados()
    {
        await CriarAsync("Mercado", new DateOnly(2026, 12, 3), pago: true);
        await CriarAsync("Salário", new DateOnly(2026, 12, 12), TipoLancamento.Recebimento);
        await CriarAsync("Água", new DateOnly(2026, 12, 5));
        var l = await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Todos);

        var mercado = l.Itens.Single(i => i.Descricao == "Mercado");
        Assert.Equal("por Bia", mercado.Por);
        Assert.Equal("Pago em 03/12", mercado.Situacao);
        Assert.Equal("− R$ 100,00", mercado.ValorTexto);
        Assert.Equal("Vence 03/12/2026 · Pago em 03/12", mercado.Detalhe);
        Assert.StartsWith("#", mercado.CategoriaCor);
        Assert.False(string.IsNullOrEmpty(mercado.CategoriaNome));

        var salario = l.Itens.Single(i => i.Descricao == "Salário");
        Assert.Equal("+ R$ 100,00", salario.ValorTexto);
        Assert.Equal("Pendente", salario.Situacao);
        Assert.Equal("Vencido", l.Itens.Single(i => i.Descricao == "Água").Situacao);
    }

    [Fact]
    public async Task Parcelado_mostra_a_parcela_e_se_repete()
    {
        await CriarAsync("Geladeira", new DateOnly(2026, 12, 20), rep: TipoRepeticao.Parcelado, total: 10);
        var item = (await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Todos)).Itens.Single();
        Assert.Equal("1/10", item.Parcela);
        Assert.True(item.TemRecorrencia);
        Assert.True(LancamentosCelular.PerguntaEscopo(item, AcaoLancamento.Editar));
        Assert.True(LancamentosCelular.PerguntaEscopo(item, AcaoLancamento.Excluir));
        Assert.False(LancamentosCelular.PerguntaEscopo(item, AcaoLancamento.DarBaixa));
    }

    [Fact]
    public async Task Usuario_vinculado_ausente_no_banco_e_informado()
    {
        Assert.True((await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Todos)).UsuarioPresente);

        _vinculado.Definir(Guid.NewGuid()); // a primeira sincronização ainda não trouxe o usuário
        Assert.False((await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Todos)).UsuarioPresente);

        _vinculado.Definir(null); // sem vínculo: não lança e não quebra
        Assert.False((await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Todos)).UsuarioPresente);
    }

    [Fact]
    public void Permissoes_somente_leitura_e_sem_usuario()
    {
        var leitura = PermissoesLancamentos.Calcular(somenteLeitura: true, usuarioPresente: true);
        Assert.Equal((false, false, false), (leitura.PodeLancar, leitura.PodeEditar, leitura.PodeAlterar));
        Assert.Equal(PermissoesLancamentos.DicaSomenteLeitura, leitura.Dica);

        var semUsuario = PermissoesLancamentos.Calcular(false, false);
        Assert.Equal((false, false, true), (semUsuario.PodeLancar, semUsuario.PodeEditar, semUsuario.PodeAlterar));
        Assert.Equal("Sincronize com o computador para começar a lançar.", semUsuario.Dica);

        var normal = PermissoesLancamentos.Calcular(false, true);
        Assert.Equal((true, true, true, (string?)null), (normal.PodeLancar, normal.PodeEditar, normal.PodeAlterar, normal.Dica));
    }

    [Fact]
    public async Task Acoes_dependem_da_situacao_e_das_permissoes()
    {
        await CriarAsync("Mercado", new DateOnly(2026, 12, 3), pago: true);
        await CriarAsync("Água", new DateOnly(2026, 12, 5));
        var itens = (await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Todos)).Itens;
        var pago = itens.Single(i => i.Pago);
        var pendente = itens.Single(i => !i.Pago);
        var normal = PermissoesLancamentos.Calcular(false, true);

        Assert.Equal(["Dar baixa", "Editar", "Excluir"], LancamentosCelular.Acoes(pendente, normal).Select(a => a.Texto));
        Assert.Equal(["Estornar", "Editar", "Excluir"], LancamentosCelular.Acoes(pago, normal).Select(a => a.Texto));
        Assert.Empty(LancamentosCelular.Acoes(pendente, PermissoesLancamentos.Calcular(true, true)));
        Assert.Equal(["Dar baixa", "Excluir"],
            LancamentosCelular.Acoes(pendente, PermissoesLancamentos.Calcular(false, false)).Select(a => a.Texto));

        var acoes = LancamentosCelular.Acoes(pago, normal);
        Assert.Equal(AcaoLancamento.Estornar, LancamentosCelular.LerAcao(acoes, "Estornar"));
        Assert.Null(LancamentosCelular.LerAcao(acoes, "Cancelar"));
        Assert.Null(LancamentosCelular.LerAcao(acoes, null));
    }

    [Fact]
    public async Task Escopo_tem_as_tres_opcoes_e_avisa_dos_pagos()
    {
        Assert.Equal(["Só este", "Este e próximos", "Todos"], LancamentosCelular.OpcoesEscopo);
        Assert.Equal(EscopoAlteracao.SoEste, LancamentosCelular.LerEscopo("Só este"));
        Assert.Equal(EscopoAlteracao.EsteEProximos, LancamentosCelular.LerEscopo("Este e próximos"));
        Assert.Equal(EscopoAlteracao.Todos, LancamentosCelular.LerEscopo("Todos"));
        Assert.Null(LancamentosCelular.LerEscopo("Cancelar"));
        Assert.Contains("já pagos não são alterados", LancamentosCelular.MensagemEscopo(AcaoLancamento.Editar));
        Assert.Contains("já pagos não são excluídos", LancamentosCelular.MensagemEscopo(AcaoLancamento.Excluir));

        await CriarAsync("Mercado", new DateOnly(2026, 12, 3), pago: true);
        var pago = (await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Todos)).Itens.Single();
        Assert.Equal(LancamentosCelular.AvisoPagosMantidos, LancamentosCelular.AvisoAposExcluir(pago, EscopoAlteracao.Todos));
        Assert.Null(LancamentosCelular.AvisoAposExcluir(pago, EscopoAlteracao.SoEste));
    }

    [Fact]
    public void Filtros_textos_e_mes()
    {
        Assert.Equal(["Todos", "Vencidos", "A vencer", "Despesas", "Recebimentos"], LancamentosCelular.Filtros.Select(f => f.Texto));
        Assert.True(LancamentosCelular.IgnoraMes(FiltroLancamentos.Vencidos));
        Assert.True(LancamentosCelular.IgnoraMes(FiltroLancamentos.AVencer));
        Assert.False(LancamentosCelular.IgnoraMes(FiltroLancamentos.Despesas));
        Assert.Equal("Todas as contas vencidas (de qualquer mês)", LancamentosCelular.AvisoFiltro(FiltroLancamentos.Vencidos));
        Assert.Null(LancamentosCelular.AvisoFiltro(FiltroLancamentos.Todos));
        Assert.Equal("Dezembro 2026", LancamentosCelular.TituloMes(2026, 12));
        Assert.Equal("Março 2027", LancamentosCelular.TituloMes(2027, 3));
    }

    [Fact]
    public void Formulario_valida_valor_e_parcelas_com_as_mensagens_do_windows()
    {
        Assert.Null(FormularioLancamentoCelular.ErroValor(""));
        Assert.Null(FormularioLancamentoCelular.ErroValor("1.234,56"));
        Assert.Equal("Valor inválido. Exemplo: 1.234,56", FormularioLancamentoCelular.ErroValor("12,3,4"));

        Assert.Null(FormularioLancamentoCelular.ErroParcelas("10", "3"));
        Assert.Equal("O total de parcelas deve estar entre 2 e 360.", FormularioLancamentoCelular.ErroParcelas("1", "1"));
        Assert.Equal("O total de parcelas deve estar entre 2 e 360.", FormularioLancamentoCelular.ErroParcelas("", "1"));
        Assert.Equal("A parcela atual deve estar entre 1 e o total.", FormularioLancamentoCelular.ErroParcelas("10", "11"));

        Assert.True(FormularioLancamentoCelular.JaPagoSugerido(Hoje, Hoje));
        Assert.False(FormularioLancamentoCelular.JaPagoSugerido(Hoje.AddDays(1), Hoje));
        Assert.Equal("Valor total (R$)", FormularioLancamentoCelular.RotuloValor(TipoRepeticao.Parcelado, true));
        Assert.Equal("Valor da parcela (R$)", FormularioLancamentoCelular.RotuloValor(TipoRepeticao.Parcelado, false));
        Assert.Equal("Já recebido", FormularioLancamentoCelular.RotuloJaPago(TipoLancamento.Recebimento));
        Assert.Null(FormularioLancamentoCelular.AvisoEscopo(EscopoAlteracao.SoEste));
        Assert.Contains("já pagos não são alterados", FormularioLancamentoCelular.AvisoEscopo(EscopoAlteracao.Todos));
        Assert.Equal("1.234,50", FormularioLancamentoCelular.ValorParaEdicao(1234.5m));
    }

    [Fact]
    public async Task Repeticao_do_item_para_edicao()
    {
        await CriarAsync("Único", new DateOnly(2026, 12, 20));
        await CriarAsync("Fixo", new DateOnly(2026, 12, 20), rep: TipoRepeticao.FixoMensal);
        await CriarAsync("Parc", new DateOnly(2026, 12, 20), rep: TipoRepeticao.Parcelado, total: 3);
        var itens = (await Consulta().CarregarAsync(2026, 12, FiltroLancamentos.Todos)).Itens;
        Lancamento E(string d) => itens.Single(i => i.Descricao == d).Entidade;
        Assert.Equal(TipoRepeticao.Unico, FormularioLancamentoCelular.RepeticaoDe(E("Único")));
        Assert.Equal(TipoRepeticao.FixoMensal, FormularioLancamentoCelular.RepeticaoDe(E("Fixo")));
        Assert.Equal(TipoRepeticao.Parcelado, FormularioLancamentoCelular.RepeticaoDe(E("Parc")));
    }
}
