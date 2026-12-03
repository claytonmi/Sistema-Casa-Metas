using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.Application;
using Financas.Application.Categorias;
using Financas.Application.Formatacao;
using Financas.Application.Lancamentos;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Mobile.Infra;

namespace Financas.Mobile.ViewModels;

/// <summary>
/// Folha de lançamento rápido e edição, com gravação pelos mesmos serviços do Windows.
/// </summary>
public partial class LancamentoFormularioViewModel(
    LancamentoService lancamentos, EdicaoService edicao, CategoriaService categoriasServico,
    SincronizacaoViewModel status, IRelogio relogio) : ObservableObject
{
    private static readonly CultureInfo PtBr = new("pt-BR");
    private static readonly TipoLancamento[] TiposValor = [TipoLancamento.Despesa, TipoLancamento.Recebimento];
    private static readonly TipoRepeticao[] RepeticoesValor = [TipoRepeticao.Unico, TipoRepeticao.FixoMensal, TipoRepeticao.Parcelado];
    private static readonly HashSet<string> Derivadas =
    [
        nameof(ErroValor), nameof(TemErroValor), nameof(ErroParcelas), nameof(TemErroParcelas), nameof(PodeSalvar),
        nameof(TemMensagemErro), nameof(RotuloValor), nameof(RotuloJaPago), nameof(MostraParcelas),
        nameof(MostraDataFim), nameof(MostraDatePickerFim), nameof(Tipo), nameof(Repeticao),
        nameof(IsDespesa), nameof(IsRecebimento), nameof(RotuloVencimento), nameof(TextoSalvar),
        nameof(GlifoMaisOpcoes), nameof(SemCategorias), nameof(LegendaValor), nameof(DescricaoVencimento),
        nameof(ResumoOpcoes), nameof(PlaceholderDescricao),
    ];

    private Guid _id;
    private Guid? _categoriaOriginalId;
    private EscopoAlteracao _escopo = EscopoAlteracao.SoEste;
    private bool _preparando;
    private int _versaoCategorias;

    /// <summary>true = salvo; false = cancelado. A tela se fecha nos dois casos.</summary>
    public event EventHandler<bool>? Concluido;

    public IReadOnlyList<string> Tipos { get; } = ["Despesa", "Recebimento"];
    public IReadOnlyList<string> Repeticoes { get; } = ["Único", "Fixo mensal", "Parcelado"];
    private List<Categoria> _categorias = [];

    [ObservableProperty] public partial IList<string> NomesCategorias { get; set; } = [];
    [ObservableProperty] public partial bool CarregandoCategorias { get; set; }
    public bool SemCategorias => !CarregandoCategorias && NomesCategorias.Count == 0;

    /// <summary>Exibe vencimento, pagamento, repetição e observação.</summary>
    [ObservableProperty] public partial bool MaisOpcoesAbertas { get; set; }
    public string GlifoMaisOpcoes => MaisOpcoesAbertas ? IconesCelular.Recolher : IconesCelular.Expandir;

    public bool IsNovo { get; private set; } = true;
    public string Titulo => IsNovo ? "Lançamento rápido" : "Editar lançamento";
    public string? AvisoEscopo { get; private set; }
    public bool TemAvisoEscopo => AvisoEscopo is not null;

    [ObservableProperty] public partial int TipoIndice { get; set; }
    [ObservableProperty] public partial int RepeticaoIndice { get; set; }
    [ObservableProperty] public partial string Descricao { get; set; } = "";
    [ObservableProperty] public partial string ValorTexto { get; set; } = "";
    /// <summary>Índice em <see cref="NomesCategorias"/>; -1 = nenhuma.</summary>
    [ObservableProperty] public partial int CategoriaIndice { get; set; } = -1;

    public Categoria? Categoria => CategoriaIndice >= 0 && CategoriaIndice < _categorias.Count ? _categorias[CategoriaIndice] : null;
    [ObservableProperty] public partial DateTime? Vencimento { get; set; }
    [ObservableProperty] public partial bool TemDataFim { get; set; }
    [ObservableProperty] public partial DateTime? DataFim { get; set; }
    [ObservableProperty] public partial string TotalParcelasTexto { get; set; } = "";
    [ObservableProperty] public partial string ParcelaAtualTexto { get; set; } = "1";
    [ObservableProperty] public partial bool JaPago { get; set; }
    [ObservableProperty] public partial string Observacao { get; set; } = "";
    [ObservableProperty] public partial string? MensagemErro { get; set; }
    [ObservableProperty] public partial bool Salvando { get; set; }

    public TipoLancamento Tipo => TiposValor[Math.Clamp(TipoIndice, 0, TiposValor.Length - 1)];
    public TipoRepeticao Repeticao => RepeticoesValor[Math.Clamp(RepeticaoIndice, 0, RepeticoesValor.Length - 1)];
    public bool IsDespesa => Tipo == TipoLancamento.Despesa;
    public bool IsRecebimento => Tipo == TipoLancamento.Recebimento;
    private string DescricaoEfetiva => IsNovo && string.IsNullOrWhiteSpace(Descricao)
        ? Categoria?.Nome ?? ""
        : Descricao ?? "";
    public string PlaceholderDescricao => IsNovo ? Categoria?.Nome ?? "Descrição opcional" : "Descrição";
    private string RotuloRepeticao => Repeticoes[Math.Clamp(RepeticaoIndice, 0, Repeticoes.Count - 1)];
    public string ResumoOpcoes => IsNovo
        ? $"{RotuloVencimento} · {RotuloRepeticao} · {EstadoPagamento}"
        : $"{RotuloVencimento} · {RotuloRepeticao}";
    private string EstadoPagamento => JaPago ? RotuloJaPago : "Pendente";
    public string LegendaValor => VisualLancamentoCelular.LegendaValor(Repeticao, IsNovo);
    public string RotuloVencimento => Vencimento is { } v ? VisualLancamentoCelular.RotuloData(DateOnly.FromDateTime(v), relogio.Hoje) : "Escolher data";
    public string DescricaoVencimento => VisualLancamentoCelular.DescricaoVencimento(RotuloVencimento);
    public string TextoSalvar => VisualLancamentoCelular.TextoSalvar(IsNovo, Salvando);
    public bool IsParcelado => Repeticao == TipoRepeticao.Parcelado;
    /// <summary>Tipo e repetição só se escolhem na criação (como no Windows).</summary>
    public bool PodeMudarTipo => IsNovo;
    /// <summary>Total e parcela atual só existem na criação.</summary>
    public bool MostraParcelas => IsNovo && IsParcelado;
    public bool MostraDataFim => IsNovo && Repeticao == TipoRepeticao.FixoMensal;
    public bool MostraDatePickerFim => MostraDataFim && TemDataFim;
    public bool MostraJaPago => IsNovo;
    public string RotuloValor => FormularioLancamentoCelular.RotuloValor(Repeticao, IsNovo);
    public string RotuloJaPago => FormularioLancamentoCelular.RotuloJaPago(Tipo);
    public string? ErroValor => FormularioLancamentoCelular.ErroValor(ValorTexto);
    public bool TemErroValor => ErroValor is not null;
    public string? ErroParcelas => MostraParcelas ? FormularioLancamentoCelular.ErroParcelas(TotalParcelasTexto, ParcelaAtualTexto) : null;
    public bool TemErroParcelas => ErroParcelas is not null;
    public bool TemMensagemErro => MensagemErro is not null;

    public bool PodeSalvar =>
        !Salvando
        && !CarregandoCategorias
        && !string.IsNullOrWhiteSpace(DescricaoEfetiva)
        && ValorParser.TryParse(ValorTexto, out _)
        && Categoria is not null
        && Vencimento is not null
        && ErroParcelas is null;

    public async Task PrepararNovoAsync()
    {
        _preparando = true;
        IsNovo = true;
        TipoIndice = 0;
        RepeticaoIndice = 0;
        var hoje = relogio.Hoje.ToDateTime(TimeOnly.MinValue);
        Vencimento = hoje;
        DataFim = hoje;
        JaPago = true;
        _preparando = false;
        await RecarregarCategoriasAsync();
        NotificarModo();
    }

    public async Task PrepararEdicaoAsync(Lancamento l, EscopoAlteracao escopo)
    {
        _preparando = true;
        IsNovo = false;
        _id = l.Id;
        _escopo = l.RecorrenciaId is null ? EscopoAlteracao.SoEste : escopo;
        _categoriaOriginalId = l.CategoriaId;
        TipoIndice = Array.IndexOf(TiposValor, l.Tipo);
        RepeticaoIndice = Array.IndexOf(RepeticoesValor, FormularioLancamentoCelular.RepeticaoDe(l));
        Descricao = l.Descricao;
        ValorTexto = FormularioLancamentoCelular.ValorParaEdicao(l.Valor);
        Vencimento = l.DataVencimento.ToDateTime(TimeOnly.MinValue);
        Observacao = l.Observacao ?? "";
        // Na edição, abre "Mais opções" se já houver observação ou repetição, para não esconder o que existe.
        MaisOpcoesAbertas = VisualLancamentoCelular.MaisOpcoesAbertasAoEditar(Observacao, Repeticao);
        AvisoEscopo = FormularioLancamentoCelular.AvisoEscopo(_escopo);
        _preparando = false;
        await RecarregarCategoriasAsync();
        CategoriaIndice = VisualLancamentoCelular.IndiceCategoria(_categorias.Select(c => c.Id).ToList(), l.CategoriaId);
        NotificarModo();
    }

    private void NotificarModo()
    {
        OnPropertyChanged(nameof(IsNovo));
        OnPropertyChanged(nameof(Titulo));
        OnPropertyChanged(nameof(PodeMudarTipo));
        OnPropertyChanged(nameof(MostraJaPago));
        OnPropertyChanged(nameof(AvisoEscopo));
        OnPropertyChanged(nameof(TemAvisoEscopo));
        Revalidar();
    }

    /// <summary>Ativas do tipo (mais a atual, na edição). A consulta roda fora da thread da UI.</summary>
    private async Task RecarregarCategoriasAsync()
    {
        var versao = ++_versaoCategorias;
        var (tipo, original) = (Tipo, _categoriaOriginalId);
        CarregandoCategorias = true;
        try
        {
            CategoriaIndice = -1;
            _categorias = [];
            NomesCategorias = [];
            var lista = await Task.Run(() => categoriasServico.ListarParaSelecaoAsync(tipo, original));
            if (versao != _versaoCategorias) return;
            _categorias = lista;
            NomesCategorias = lista.Select(c => c.Nome).ToList();
            if (IsNovo)
                CategoriaIndice = lista.FindIndex(c => string.Equals(c.Nome.Trim(), "Outros", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (versao == _versaoCategorias) CarregandoCategorias = false;
        }
    }

    [RelayCommand]
    private void EscolherDespesa() => EscolherTipo(TipoLancamento.Despesa);

    [RelayCommand]
    private void EscolherRecebimento() => EscolherTipo(TipoLancamento.Recebimento);

    /// <summary>O tipo só muda na criação (como no seletor antigo, que ficava desabilitado na edição).</summary>
    private void EscolherTipo(TipoLancamento tipo)
    {
        TipoIndice = Array.IndexOf(TiposValor, VisualLancamentoCelular.TipoAposEscolha(IsNovo, Tipo, tipo));
    }

    [RelayCommand]
    private void AlternarJaPago() => JaPago = !JaPago;

    [RelayCommand]
    private void AlternarMaisOpcoes() => MaisOpcoesAbertas = !MaisOpcoesAbertas;

    partial void OnTipoIndiceChanged(int value)
    {
        if (_preparando || !IsNovo) return;
        CategoriaIndice = -1;
        _ = TrocarCategoriasAsync();
    }

    private async Task TrocarCategoriasAsync()
    {
        try { await RecarregarCategoriasAsync(); }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Formulario.Categorias");
            MensagemErro = SincronizadorCelular.MensagemErroInesperado;
        }
    }

    partial void OnVencimentoChanged(DateTime? value)
    {
        if (!_preparando && IsNovo && value is { } d)
            JaPago = FormularioLancamentoCelular.JaPagoSugerido(DateOnly.FromDateTime(d), relogio.Hoje);
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } nome && !Derivadas.Contains(nome)) Revalidar();
    }

    private void Revalidar()
    {
        OnPropertyChanged(nameof(Tipo));
        OnPropertyChanged(nameof(Repeticao));
        OnPropertyChanged(nameof(IsDespesa));
        OnPropertyChanged(nameof(IsRecebimento));
        OnPropertyChanged(nameof(ResumoOpcoes));
        OnPropertyChanged(nameof(PlaceholderDescricao));
        OnPropertyChanged(nameof(LegendaValor));
        OnPropertyChanged(nameof(RotuloVencimento));
        OnPropertyChanged(nameof(DescricaoVencimento));
        OnPropertyChanged(nameof(TextoSalvar));
        OnPropertyChanged(nameof(GlifoMaisOpcoes));
        OnPropertyChanged(nameof(SemCategorias));
        OnPropertyChanged(nameof(RotuloValor));
        OnPropertyChanged(nameof(RotuloJaPago));
        OnPropertyChanged(nameof(MostraParcelas));
        OnPropertyChanged(nameof(MostraDataFim));
        OnPropertyChanged(nameof(MostraDatePickerFim));
        OnPropertyChanged(nameof(ErroValor));
        OnPropertyChanged(nameof(TemErroValor));
        OnPropertyChanged(nameof(ErroParcelas));
        OnPropertyChanged(nameof(TemErroParcelas));
        OnPropertyChanged(nameof(TemMensagemErro));
        OnPropertyChanged(nameof(PodeSalvar));
        SalvarCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Nunca lança: regra de negócio mostra a mensagem do serviço; o resto vai ao log.</summary>
    [RelayCommand(CanExecute = nameof(PodeSalvar))]
    private async Task SalvarAsync()
    {
        if (!PodeSalvar) return;
        if (!ValorParser.TryParse(ValorTexto, out var valor) || Categoria is not { } categoria || Vencimento is not { } venc) return;
        var vencimento = DateOnly.FromDateTime(venc);
        Salvando = true;
        MensagemErro = null;
        try
        {
            if (status.SomenteLeitura)
            {
                MensagemErro = PermissoesLancamentos.DicaSomenteLeitura;
                return;
            }

            if (IsNovo)
            {
                var novo = new NovoLancamento(
                    Tipo, DescricaoEfetiva, valor, categoria.Id, vencimento, Repeticao,
                    DataFim: MostraDataFim && TemDataFim && DataFim is { } fim ? DateOnly.FromDateTime(fim) : null,
                    TotalParcelas: IsParcelado ? int.Parse(TotalParcelasTexto.Trim(), PtBr) : null,
                    ParcelaAtual: IsParcelado ? int.Parse(ParcelaAtualTexto.Trim(), PtBr) : 1,
                    JaPago: JaPago,
                    Observacao: Observacao);
                await Task.Run(() => lancamentos.CriarAsync(novo));
            }
            else
            {
                var alteracao = new AlteracaoLancamento(Descricao, valor, categoria.Id, vencimento, Observacao);
                var (id, escopo) = (_id, _escopo);
                await Task.Run(() => edicao.EditarAsync(id, alteracao, escopo));
            }
            Concluir(true);
        }
        catch (RegraNegocioException ex)
        {
            MensagemErro = ex.Message;
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Formulario.Salvar");
            MensagemErro = SincronizadorCelular.MensagemErroInesperado;
        }
        finally
        {
            Salvando = false;
        }
    }

    [RelayCommand]
    private void Cancelar() => Concluir(false);

    private void Concluir(bool salvo)
    {
        try { Concluido?.Invoke(this, salvo); }
        catch (Exception ex) { Registro.Erro(ex, "Formulario.Concluido"); }
    }
}
