using Financas.Application.Lancamentos;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;

namespace Financas.Application.Tests;

/// <summary>Ícones das categorias, data "Hoje/Ontem" e valor em destaque do formulário do celular.</summary>
public class VisualLancamentoCelularTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 10);

    [Theory]
    [InlineData("Mercado", IconeCategoria.Mercado)]
    [InlineData("Supermercado", IconeCategoria.Mercado)]
    [InlineData("Alimentação", IconeCategoria.Alimentacao)]
    [InlineData("ALIMENTACAO", IconeCategoria.Alimentacao)]
    [InlineData("Transporte", IconeCategoria.Transporte)]
    [InlineData("Carro", IconeCategoria.Transporte)]
    [InlineData("Combustível", IconeCategoria.Combustivel)]
    [InlineData("Moradia", IconeCategoria.Moradia)]
    [InlineData("Casa", IconeCategoria.Moradia)]
    [InlineData("Lazer", IconeCategoria.Lazer)]
    [InlineData("Saúde", IconeCategoria.Saude)]
    [InlineData("Drogaria", IconeCategoria.Saude)]
    [InlineData("Plano de saúde", IconeCategoria.Saude)]
    [InlineData("Educação", IconeCategoria.Educacao)]
    [InlineData("Assinaturas", IconeCategoria.Assinaturas)]
    [InlineData("Vestuário", IconeCategoria.Vestuario)]
    [InlineData("Contas", IconeCategoria.Contas)]
    [InlineData("Conta de luz", IconeCategoria.Contas)]
    [InlineData("Salário", IconeCategoria.Dinheiro)]
    [InlineData("Freelance", IconeCategoria.Dinheiro)]
    [InlineData("Rendimentos", IconeCategoria.Dinheiro)]
    [InlineData("Investimentos", IconeCategoria.Investimentos)]
    [InlineData("Outros", IconeCategoria.Outros)]
    [InlineData("Outras receitas", IconeCategoria.Dinheiro)]
    [InlineData("  pets  ", IconeCategoria.Pets)]
    [InlineData("Renda fixa", IconeCategoria.Investimentos)] // expressão ganha de "renda" (salário)
    [InlineData("Renda", IconeCategoria.Dinheiro)]
    [InlineData("Reserva de hotel", IconeCategoria.Viagem)] // Viagem vem antes de Investimentos
    [InlineData("Reserva de emergência", IconeCategoria.Investimentos)]
    public void IconeDe_NomesConhecidos(string nome, IconeCategoria esperado) =>
        Assert.Equal(esperado, VisualLancamentoCelular.IconeDe(nome));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Casamento")] // "casa" só vale como palavra inteira
    [InlineData("Xyz")]
    [InlineData("Contabilidade")] // "conta" só vale como palavra inteira
    [InlineData("Contador")]
    public void IconeDe_Desconhecido_FicaSemIcone(string? nome) =>
        Assert.Equal(IconeCategoria.Nenhum, VisualLancamentoCelular.IconeDe(nome));

    [Fact]
    public void RotuloData_HojeOntemOuData()
    {
        Assert.Equal("Hoje", VisualLancamentoCelular.RotuloData(Hoje, Hoje));
        Assert.Equal("Ontem", VisualLancamentoCelular.RotuloData(Hoje.AddDays(-1), Hoje));
        Assert.Equal("11/12/2026", VisualLancamentoCelular.RotuloData(Hoje.AddDays(1), Hoje));
        Assert.Equal("08/12/2026", VisualLancamentoCelular.RotuloData(Hoje.AddDays(-2), Hoje));
        Assert.Equal("Ontem", VisualLancamentoCelular.RotuloData(new DateOnly(2025, 12, 31), new DateOnly(2026, 1, 1)));
    }

    [Theory]
    [InlineData(null, "R$ 0,00")]
    [InlineData("", "R$ 0,00")]
    [InlineData("12,3,4", "R$ 0,00")]
    [InlineData("12", "R$ 12,00")]
    [InlineData("1234,5", "R$ 1.234,50")]
    [InlineData("1.234,56", "R$ 1.234,56")]
    public void ValorEmDestaque_FormataEnquantoDigita(string? texto, string esperado) =>
        Assert.Equal(esperado, VisualLancamentoCelular.ValorEmDestaque(texto));

    [Fact]
    public void TamanhoValorEmDestaque_DiminuiParaValoresLongos()
    {
        Assert.Equal(46, VisualLancamentoCelular.TamanhoValorEmDestaque("R$ 1.234,56"));
        Assert.Equal(46, VisualLancamentoCelular.TamanhoValorEmDestaque(new string('x', 11)));
        Assert.Equal(38, VisualLancamentoCelular.TamanhoValorEmDestaque(new string('x', 12)));
        Assert.Equal(38, VisualLancamentoCelular.TamanhoValorEmDestaque(new string('x', 14)));
        Assert.Equal(30, VisualLancamentoCelular.TamanhoValorEmDestaque(new string('x', 15)));
        Assert.Equal(38, VisualLancamentoCelular.TamanhoValorEmDestaque("R$ 123.456,78"));
        Assert.Equal(30, VisualLancamentoCelular.TamanhoValorEmDestaque("R$ 12.345.678,90"));
    }

    [Fact]
    public void LegendaValor_ParceladoDizTotalOuParcela()
    {
        Assert.Equal("Valor do lançamento", VisualLancamentoCelular.LegendaValor(TipoRepeticao.Unico, novo: true));
        Assert.Equal("Valor do lançamento", VisualLancamentoCelular.LegendaValor(TipoRepeticao.FixoMensal, novo: false));
        Assert.Equal("Valor total", VisualLancamentoCelular.LegendaValor(TipoRepeticao.Parcelado, novo: true));
        Assert.Equal("Valor da parcela", VisualLancamentoCelular.LegendaValor(TipoRepeticao.Parcelado, novo: false));
    }

    [Fact]
    public void TextoSalvar_PorModo()
    {
        Assert.Equal("Salvar lançamento", VisualLancamentoCelular.TextoSalvar(novo: true, salvando: false));
        Assert.Equal("Salvar alterações", VisualLancamentoCelular.TextoSalvar(novo: false, salvando: false));
        Assert.Equal("Salvando…", VisualLancamentoCelular.TextoSalvar(novo: true, salvando: true));
    }

    [Fact]
    public void DescricaoVencimento_ParaLeitorDeTela() =>
        Assert.Equal("Vencimento: Hoje", VisualLancamentoCelular.DescricaoVencimento("Hoje"));

    [Fact]
    public void TipoAposEscolha_SoMudaNaCriacao()
    {
        Assert.Equal(TipoLancamento.Recebimento, VisualLancamentoCelular.TipoAposEscolha(novo: true, TipoLancamento.Despesa, TipoLancamento.Recebimento));
        Assert.Equal(TipoLancamento.Despesa, VisualLancamentoCelular.TipoAposEscolha(novo: false, TipoLancamento.Despesa, TipoLancamento.Recebimento));
    }

    [Fact]
    public void IndiceCategoria_AchaAEditadaOuNenhuma()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        Assert.Equal(1, VisualLancamentoCelular.IndiceCategoria([a, b], b));
        Assert.Equal(-1, VisualLancamentoCelular.IndiceCategoria([a, b], null)); // troca de tipo: escolha descartada
        Assert.Equal(-1, VisualLancamentoCelular.IndiceCategoria([a], b));
        Assert.Equal(-1, VisualLancamentoCelular.IndiceCategoria([], a));
    }

    [Theory]
    [InlineData(null, TipoRepeticao.Unico, false)]
    [InlineData("  ", TipoRepeticao.Unico, false)]
    [InlineData("nota", TipoRepeticao.Unico, true)]
    [InlineData(null, TipoRepeticao.FixoMensal, true)]
    [InlineData(null, TipoRepeticao.Parcelado, true)]
    public void MaisOpcoesAbertasAoEditar_SeHaObservacaoOuRepeticao(string? observacao, TipoRepeticao repeticao, bool esperado) =>
        Assert.Equal(esperado, VisualLancamentoCelular.MaisOpcoesAbertasAoEditar(observacao, repeticao));
}
