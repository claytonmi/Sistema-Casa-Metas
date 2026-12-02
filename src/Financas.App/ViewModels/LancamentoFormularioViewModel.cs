using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.Infra;
using Financas.Application;
using Financas.Application.Categorias;
using Financas.Application.Formatacao;
using Financas.Application.Lancamentos;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.App.ViewModels;

/// <summary>Formulário de novo lançamento ou de edição (spec §11.4). Sem tipos de WPF: o diálogo é aberto por IDialogos.</summary>
public partial class LancamentoFormularioViewModel(
    LancamentoService lancamentos, EdicaoService edicao, CategoriaService categoriasServico, IRelogio relogio)
    : ObservableObject
{
    private static readonly CultureInfo PtBr = new("pt-BR");
    private static readonly HashSet<string> Derivadas =
    [
        nameof(ErroValor), nameof(TemErroValor), nameof(ErroParcelas), nameof(TemErroParcelas),
        nameof(PodeSalvar), nameof(MensagemErro), nameof(TemMensagemErro), nameof(Salvando),
    ];

    private Guid _id;
    private Guid? _categoriaOriginalId;
    private EscopoAlteracao _escopo = EscopoAlteracao.SoEste;
    private bool _preparando;
    private int _versaoCategorias;

    /// <summary>true = salvo; false = cancelado.</summary>
    public event EventHandler<bool>? Concluido;

    public IReadOnlyList<Opcao<TipoLancamento>> Tipos { get; } =
    [
        new(TipoLancamento.Despesa, "Despesa"),
        new(TipoLancamento.Recebimento, "Recebimento"),
    ];

    public IReadOnlyList<Opcao<TipoRepeticao>> Repeticoes { get; } =
    [
        new(TipoRepeticao.Unico, "Único"),
        new(TipoRepeticao.FixoMensal, "Fixo mensal"),
        new(TipoRepeticao.Parcelado, "Parcelado"),
    ];

    public ObservableCollection<Categoria> Categorias { get; } = [];

    public bool IsNovo { get; private set; } = true;
    public bool IsEdicao => !IsNovo;
    public string Titulo => IsNovo ? "Novo lançamento" : "Editar lançamento";
    public string? AvisoEscopo { get; private set; }
    public bool TemAvisoEscopo => AvisoEscopo is not null;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(RotuloJaPago))]
    private TipoLancamento _tipo = TipoLancamento.Despesa;

    [ObservableProperty] private string _descricao = "";
    [ObservableProperty] private string _valorTexto = "";
    [ObservableProperty] private Guid? _categoriaId;
    [ObservableProperty] private DateTime? _vencimento;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsFixo), nameof(IsParcelado), nameof(MostraParcelas), nameof(MostraDataFim), nameof(RotuloValor))]
    private TipoRepeticao _repeticao = TipoRepeticao.Unico;

    [ObservableProperty] private DateTime? _dataFim;
    [ObservableProperty] private string _totalParcelasTexto = "";
    [ObservableProperty] private string _parcelaAtualTexto = "1";
    [ObservableProperty] private bool _jaPago;
    [ObservableProperty] private string _observacao = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemMensagemErro))] private string? _mensagemErro;
    [ObservableProperty] private bool _salvando;

    public bool IsFixo => Repeticao == TipoRepeticao.FixoMensal;
    public bool IsParcelado => Repeticao == TipoRepeticao.Parcelado;
    /// <summary>Total e parcela atual só existem na criação.</summary>
    public bool MostraParcelas => IsNovo && IsParcelado;
    public bool MostraDataFim => IsNovo && IsFixo;
    public string RotuloValor => IsParcelado ? (IsNovo ? "Valor total (R$)" : "Valor da parcela (R$)") : "Valor (R$)";
    public string RotuloJaPago => Tipo == TipoLancamento.Recebimento ? "Já recebido" : "Já pago";

    public string? ErroValor =>
        ValorTexto.Trim().Length > 0 && !ValorParser.TryParse(ValorTexto, out _) ? "Valor inválido. Exemplo: 1.234,56" : null;
    public bool TemErroValor => ErroValor is not null;
    public bool TemMensagemErro => MensagemErro is not null;

    public string? ErroParcelas
    {
        get
        {
            if (!MostraParcelas) return null;
            if (!int.TryParse(TotalParcelasTexto, NumberStyles.None, PtBr, out var total) || total is < 2 or > 360)
                return "O total de parcelas deve estar entre 2 e 360.";
            if (!int.TryParse(ParcelaAtualTexto, NumberStyles.None, PtBr, out var atual) || atual < 1 || atual > total)
                return "A parcela atual deve estar entre 1 e o total.";
            return null;
        }
    }
    public bool TemErroParcelas => ErroParcelas is not null;

    public bool PodeSalvar =>
        !Salvando
        && Descricao.Trim().Length > 0
        && ValorParser.TryParse(ValorTexto, out _)
        && CategoriaId is not null
        && Vencimento is not null
        && ErroParcelas is null;

    public async Task PrepararNovoAsync()
    {
        _preparando = true;
        IsNovo = true;
        Tipo = TipoLancamento.Despesa;
        Vencimento = relogio.Hoje.ToDateTime(TimeOnly.MinValue);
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
        Tipo = l.Tipo;
        Descricao = l.Descricao;
        ValorTexto = l.Valor.ToString("N2", PtBr);
        Vencimento = l.DataVencimento.ToDateTime(TimeOnly.MinValue);
        Repeticao = l.RecorrenciaId is null ? TipoRepeticao.Unico
            : l.NumeroParcela is null ? TipoRepeticao.FixoMensal : TipoRepeticao.Parcelado;
        Observacao = l.Observacao ?? "";
        AvisoEscopo = _escopo == EscopoAlteracao.SoEste ? null
            : "Em alterações em lote só o dia do vencimento pode mudar (o mês é mantido). Lançamentos já pagos não são alterados.";
        _preparando = false;
        await RecarregarCategoriasAsync();
        CategoriaId = l.CategoriaId;
        NotificarModo();
    }

    private void NotificarModo()
    {
        OnPropertyChanged(nameof(IsNovo));
        OnPropertyChanged(nameof(IsEdicao));
        OnPropertyChanged(nameof(Titulo));
        OnPropertyChanged(nameof(AvisoEscopo));
        OnPropertyChanged(nameof(TemAvisoEscopo));
        OnPropertyChanged(nameof(MostraParcelas));
        OnPropertyChanged(nameof(MostraDataFim));
        OnPropertyChanged(nameof(RotuloValor));
        Revalidar();
    }

    private async Task RecarregarCategoriasAsync()
    {
        var versao = ++_versaoCategorias;
        var lista = await categoriasServico.ListarParaSelecaoAsync(Tipo, _categoriaOriginalId);
        if (versao != _versaoCategorias) return; // resposta antiga: o tipo mudou de novo
        Categorias.Clear();
        foreach (var c in lista) Categorias.Add(c);
    }

    partial void OnTipoChanged(TipoLancamento value)
    {
        if (_preparando || !IsNovo) return;
        CategoriaId = null;
        AoTrocarTipoAsync();
    }

    // async void de propósito: exceções vão ao tratador global em vez de se perderem numa Task descartada.
    private async void AoTrocarTipoAsync() => await RecarregarCategoriasAsync();

    partial void OnVencimentoChanged(DateTime? value)
    {
        // "Já pago" acompanha a data enquanto se cadastra: hoje ou passado marca, futuro desmarca.
        if (!_preparando && IsNovo && value is { } d) JaPago = DateOnly.FromDateTime(d) <= relogio.Hoje;
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } nome && !Derivadas.Contains(nome)) Revalidar();
    }

    private void Revalidar()
    {
        OnPropertyChanged(nameof(ErroValor));
        OnPropertyChanged(nameof(TemErroValor));
        OnPropertyChanged(nameof(ErroParcelas));
        OnPropertyChanged(nameof(TemErroParcelas));
        OnPropertyChanged(nameof(PodeSalvar));
        SalvarCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(PodeSalvar))]
    private async Task SalvarAsync()
    {
        if (!ValorParser.TryParse(ValorTexto, out var valor) || CategoriaId is not { } categoria || Vencimento is not { } venc) return;
        var vencimento = DateOnly.FromDateTime(venc);
        Salvando = true;
        MensagemErro = null;
        try
        {
            if (IsNovo)
            {
                await lancamentos.CriarAsync(new NovoLancamento(
                    Tipo, Descricao, valor, categoria, vencimento, Repeticao,
                    DataFim: IsFixo && DataFim is { } fim ? DateOnly.FromDateTime(fim) : null,
                    TotalParcelas: IsParcelado ? int.Parse(TotalParcelasTexto, PtBr) : null,
                    ParcelaAtual: IsParcelado ? int.Parse(ParcelaAtualTexto, PtBr) : 1,
                    JaPago: JaPago,
                    Observacao: Observacao));
            }
            else
            {
                await edicao.EditarAsync(_id, new AlteracaoLancamento(Descricao, valor, categoria, vencimento, Observacao), _escopo);
            }
            Concluido?.Invoke(this, true);
        }
        catch (RegraNegocioException ex)
        {
            MensagemErro = ex.Message;
        }
        catch (Exception ex)
        {
            RegistroErros.Gravar(ex);
            MensagemErro = $"Não foi possível salvar: {ex.Message}";
        }
        finally
        {
            Salvando = false;
        }
    }

    [RelayCommand]
    private void Cancelar() => Concluido?.Invoke(this, false);
}
