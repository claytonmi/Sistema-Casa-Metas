using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Financas.App.Infra;
using Financas.App.Mensagens;
using Financas.Application;
using Financas.Application.Categorias;
using Financas.Application.Usuarios;
using Financas.Application.Lancamentos;
using Financas.Domain;

namespace Financas.App.ViewModels;

public enum TipoFiltro { Todos, Recebimentos, Despesas }

public partial class LancamentosViewModel : ObservableObject
{
    private readonly LancamentoService _lancamentos;
    private readonly EdicaoService _edicao;
    private readonly CategoriaService _categorias;
    private readonly UsuarioService _usuarios;
    private readonly IRelogio _relogio;
    private readonly IDialogos _dialogos;
    private readonly Func<LancamentoFormularioViewModel> _novoFormulario;
    private readonly Func<DarBaixaViewModel> _novaBaixa;

    private List<LancamentoItem> _todos = [];
    private int _versaoCarga;
    private bool _fonteEspecial;

    public LancamentosViewModel(
        LancamentoService lancamentos, EdicaoService edicao, CategoriaService categorias, UsuarioService usuarios,
        MesNavegavel mes, IRelogio relogio, IDialogos dialogos,
        Func<LancamentoFormularioViewModel> novoFormulario, Func<DarBaixaViewModel> novaBaixa)
    {
        _lancamentos = lancamentos;
        _edicao = edicao;
        _categorias = categorias;
        _usuarios = usuarios;
        Mes = mes;
        _relogio = relogio;
        _dialogos = dialogos;
        _novoFormulario = novoFormulario;
        _novaBaixa = novaBaixa;

        Mes.PropertyChanged += AoMudarMes;
        WeakReferenceMessenger.Default.Register<LancamentosViewModel, FiltrarLancamentosMensagem>(
            this, static (r, m) => r.AplicarFiltro(m.Filtro));
    }

    public MesNavegavel Mes { get; }
    public ObservableCollection<LancamentoItem> Itens { get; } = [];

    public IReadOnlyList<Opcao<TipoFiltro>> Tipos { get; } =
    [
        new(TipoFiltro.Todos, "Todos os tipos"),
        new(TipoFiltro.Recebimentos, "Recebimentos"),
        new(TipoFiltro.Despesas, "Despesas"),
    ];

    public IReadOnlyList<Opcao<StatusFiltro>> Situacoes { get; } =
    [
        new(StatusFiltro.Todos, "Todas as situações"),
        new(StatusFiltro.Pendentes, "Pendentes"),
        new(StatusFiltro.Pagos, "Pagos / recebidos"),
        new(StatusFiltro.Vencidos, "Vencidos"),
        new(StatusFiltro.AVencer, "A vencer (7 dias)"),
    ];

    /// <summary>Categorias do filtro; Valor 0 = todas.</summary>
    [ObservableProperty] private IReadOnlyList<Opcao<Guid>> _categoriasFiltro = [new(Guid.Empty, "Todas as categorias")];

    [ObservableProperty] private TipoFiltro _tipoFiltro = TipoFiltro.Todos;
    [ObservableProperty] private StatusFiltro _statusFiltro = StatusFiltro.Todos;
    [ObservableProperty] private Guid _categoriaFiltro;
    [ObservableProperty] private string _busca = "";

    /// <summary>Mensagem informativa da última ação (ex.: pagos mantidos na exclusão em lote).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemAviso))] private string? _aviso;
    public bool TemAviso => Aviso is not null;

    /// <summary>Coluna escolhida no cabeçalho da grade; nulo = ordem padrão (vencimento, descrição).</summary>
    [ObservableProperty] private ColunaLancamento? _ordenacao;
    [ObservableProperty] private bool _ordemDecrescente;

    /// <summary>Clique no cabeçalho: 1º clique crescente, cliques seguintes na mesma coluna alternam o sentido.</summary>
    public void OrdenarPor(ColunaLancamento coluna)
    {
        if (Ordenacao == coluna)
            OrdemDecrescente = !OrdemDecrescente;
        else
        {
            OrdemDecrescente = false;
            Ordenacao = coluna;
        }
        Reaplicar();
    }

    [ObservableProperty] private int _quantidade;
    /// <summary>Alguma linha visível é parcela de compra parcelada (a coluna "Valor total" só aparece então).</summary>
    [ObservableProperty] private bool _temParcelado;
    [ObservableProperty] private decimal _totalRecebimentos;
    [ObservableProperty] private decimal _totalDespesas;
    [ObservableProperty] private decimal _saldo;

    partial void OnTipoFiltroChanged(TipoFiltro value) => Reaplicar();
    partial void OnStatusFiltroChanged(StatusFiltro value)
    {
        OnPropertyChanged(nameof(EhVencidos));
        OnPropertyChanged(nameof(EhAVencer));
        // Vencidos e A vencer vêm de outra consulta (todos os meses); as demais situações usam o mês exibido.
        if (value is StatusFiltro.Vencidos or StatusFiltro.AVencer || _fonteEspecial) AoMudarFonte();
        else Reaplicar();
    }

    public bool EhVencidos => StatusFiltro == StatusFiltro.Vencidos;
    public bool EhAVencer => StatusFiltro == StatusFiltro.AVencer;

    private async void AoMudarFonte() => await CarregarAsync();
    partial void OnCategoriaFiltroChanged(Guid value) => Reaplicar();
    partial void OnBuscaChanged(string value) => Reaplicar();

    /// <summary>Usado pelo clique nos alertas do Início: mostra só a situação pedida, limpando os demais filtros.</summary>
    public void AplicarFiltro(StatusFiltro filtro)
    {
        TipoFiltro = TipoFiltro.Todos;
        CategoriaFiltro = Guid.Empty;
        Busca = "";
        StatusFiltro = filtro;
    }

    [RelayCommand]
    private void LimparFiltros() => AplicarFiltro(StatusFiltro.Todos);

    private async void AoMudarMes(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MesNavegavel.Ano) or nameof(MesNavegavel.Mes))
            await CarregarAsync();
    }

    /// <summary>Recarrega o mês selecionado preservando os filtros. Cargas antigas que terminam depois são descartadas.</summary>
    public async Task CarregarAsync()
    {
        var versao = ++_versaoCarga;
        var especial = StatusFiltro is StatusFiltro.Vencidos or StatusFiltro.AVencer;
        var lista = StatusFiltro switch
        {
            StatusFiltro.Vencidos => await _lancamentos.VencidosAsync(),
            StatusFiltro.AVencer => await _lancamentos.AVencerAsync(),
            _ => await _lancamentos.DoMesAsync(Mes.Ano, Mes.Mes),
        };
        var totais = await _lancamentos.TotaisParceladosAsync(lista);
        var categorias = await _categorias.TodasAsync();
        var nomes = (await _usuarios.TodosAsync(true)).ToDictionary(u => u.Id, u => u.Nome);
        if (versao != _versaoCarga) return;

        var hoje = _relogio.Hoje;
        _fonteEspecial = especial;
        _todos = lista.Select(l => new LancamentoItem(l, hoje, nomes.GetValueOrDefault(l.UsuarioId),
            l.RecorrenciaId is { } r && totais.TryGetValue(r, out var total) ? total : null)).ToList();

        var opcoes = new List<Opcao<Guid>> { new(Guid.Empty, "Todas as categorias") };
        opcoes.AddRange(categorias
            .OrderBy(c => c.Nome, StringComparer.CurrentCultureIgnoreCase)
            .Select(c => new Opcao<Guid>(c.Id, c.Nome)));
        if (!opcoes.SequenceEqual(CategoriasFiltro))
        {
            var selecionada = opcoes.Any(o => o.Valor == CategoriaFiltro) ? CategoriaFiltro : Guid.Empty;
            CategoriasFiltro = opcoes;
            CategoriaFiltro = selecionada;
            OnPropertyChanged(nameof(CategoriaFiltro));
        }

        Reaplicar();
    }

    private void Reaplicar()
    {
        var hoje = _relogio.Hoje;
        var filtrados = OrdenacaoLancamentos.Ordenar(_todos.Where(i => Atende(i, hoje)), Ordenacao, OrdemDecrescente);

        Itens.Clear();
        foreach (var i in filtrados) Itens.Add(i);

        Quantidade = filtrados.Count;
        TemParcelado = filtrados.Any(i => i.EhParcelado);
        TotalRecebimentos = filtrados.Where(i => i.Tipo == TipoLancamento.Recebimento).Sum(i => i.Valor);
        TotalDespesas = filtrados.Where(i => i.Tipo == TipoLancamento.Despesa).Sum(i => i.Valor);
        Saldo = TotalRecebimentos - TotalDespesas;
    }

    private bool Atende(LancamentoItem i, DateOnly hoje)
    {
        if (TipoFiltro == TipoFiltro.Recebimentos && i.Tipo != TipoLancamento.Recebimento) return false;
        if (TipoFiltro == TipoFiltro.Despesas && i.Tipo != TipoLancamento.Despesa) return false;
        if (CategoriaFiltro != Guid.Empty && i.Entidade.CategoriaId != CategoriaFiltro) return false;

        var ok = StatusFiltro switch
        {
            StatusFiltro.Pendentes => !i.Pago,
            StatusFiltro.Pagos => i.Pago,
            StatusFiltro.Vencidos => i.Vencido,
            StatusFiltro.AVencer => !i.Pago,
            _ => true,
        };
        if (!ok) return false;

        var termo = Busca.Trim();
        return termo.Length == 0 ||
               CultureInfo.CurrentCulture.CompareInfo.IndexOf(
                   i.Descricao, termo, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    }

    // ---- Ações ----

    [RelayCommand]
    private Task NovoAsync() => ExecutarAsync(async () =>
    {
        var form = _novoFormulario();
        await form.PrepararNovoAsync();
        if (await _dialogos.MostrarFormularioAsync(form)) await CarregarAsync();
    });

    // Disponibilidade dos comandos da linha (botões e menu de contexto).
    private static bool TemItem(LancamentoItem? item) => item is not null;
    private static bool PodeDarBaixa(LancamentoItem? item) => item is { PodeDarBaixa: true };
    private static bool PodeEstornar(LancamentoItem? item) => item is { PodeEstornar: true };
    private static bool PodeEncerrarRepeticao(LancamentoItem? item) => item is { EhFixoMensal: true };

    [RelayCommand(CanExecute = nameof(TemItem))]
    private Task EditarAsync(LancamentoItem item) => ExecutarAsync(async () =>
    {
        var escopo = await EscopoAsync(item);
        if (escopo is null) return;

        var form = _novoFormulario();
        await form.PrepararEdicaoAsync(item.Entidade, escopo.Value);
        if (await _dialogos.MostrarFormularioAsync(form)) await CarregarAsync();
    });

    [RelayCommand(CanExecute = nameof(TemItem))]
    private Task ExcluirAsync(LancamentoItem item) => ExecutarAsync(async () =>
    {
        EscopoAlteracao escopo;
        if (item.TemRecorrencia)
        {
            if (await _dialogos.PerguntarEscopoAsync() is not { } e) return;
            escopo = e;
        }
        else
        {
            if (!await _dialogos.ConfirmarAsync("Excluir lançamento", $"Excluir \"{item.Descricao}\"?")) return;
            escopo = EscopoAlteracao.SoEste;
        }

        await _edicao.ExcluirAsync(item.Id, escopo);
        await CarregarAsync();
        // Os escopos em lote nunca removem lançamentos pagos: avisa quando o item clicado era um deles.
        if (item.Pago && escopo != EscopoAlteracao.SoEste) Aviso = "Lançamentos já pagos foram mantidos.";
    });

    [RelayCommand(CanExecute = nameof(PodeDarBaixa))]
    private Task DarBaixaAsync(LancamentoItem item) => ExecutarAsync(async () =>
    {
        var baixa = _novaBaixa();
        baixa.Preparar(item);
        if (await _dialogos.MostrarBaixaAsync(baixa)) await CarregarAsync();
    });

    [RelayCommand(CanExecute = nameof(PodeEstornar))]
    private Task EstornarAsync(LancamentoItem item) => ExecutarAsync(async () =>
    {
        if (!await _dialogos.ConfirmarAsync("Estornar baixa", $"Voltar \"{item.Descricao}\" para pendente?")) return;
        await _lancamentos.EstornarAsync(item.Id);
        await CarregarAsync();
    });

    [RelayCommand(CanExecute = nameof(PodeEncerrarRepeticao))]
    private Task EncerrarRepeticaoAsync(LancamentoItem item) => ExecutarAsync(async () =>
    {
        if (item.RecorrenciaId is not { } recorrenciaId) return;
        var data = await _dialogos.PerguntarDataAsync(
            "Encerrar repetição",
            "Encerrar a partir de qual data? Lançamentos pendentes desta data em diante serão removidos; os pagos são mantidos.",
            item.Vencimento);
        if (data is null) return;

        await _edicao.EncerrarRepeticaoAsync(recorrenciaId, data.Value);
        await CarregarAsync();
    });

    private async Task<EscopoAlteracao?> EscopoAsync(LancamentoItem item) =>
        item.TemRecorrencia ? await _dialogos.PerguntarEscopoAsync() : EscopoAlteracao.SoEste;

    /// <summary>Erros de regra de negócio viram diálogo; a lista é recarregada porque o estado pode ter mudado.</summary>
    private async Task ExecutarAsync(Func<Task> acao)
    {
        Aviso = null;
        try
        {
            await acao();
        }
        catch (RegraNegocioException ex)
        {
            await _dialogos.MostrarErroAsync(ex.Message);
            await CarregarAsync();
        }
    }
}
