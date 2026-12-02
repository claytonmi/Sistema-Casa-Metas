using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Financas.App.Infra;
using Financas.App.Mensagens;
using Financas.App.ViewModels.Graficos;
using Financas.Application;
using Financas.Domain;
using Financas.Application.Painel;

namespace Financas.App.ViewModels;

public partial class InicioViewModel : ObservableObject
{
    private readonly ResumoService _resumo;
    private readonly PainelService _painel;
    private readonly GraficoViewModelFactory _fabrica;
    private readonly IRelogio _relogio;
    private readonly IDialogos _dialogos;
    private readonly INavegacao _navegacao;
    private readonly Func<PersonalizarPainelViewModel> _novoPersonalizar;
    private int _versaoCarga;

    public InicioViewModel(
        ResumoService resumo, PainelService painel, GraficoViewModelFactory fabrica,
        MesNavegavel mes, IRelogio relogio, IDialogos dialogos, INavegacao navegacao,
        Func<PersonalizarPainelViewModel> novoPersonalizar)
    {
        _resumo = resumo;
        _painel = painel;
        _fabrica = fabrica;
        Mes = mes;
        _relogio = relogio;
        _dialogos = dialogos;
        _navegacao = navegacao;
        _novoPersonalizar = novoPersonalizar;
        Mes.PropertyChanged += AoMudarMes;
    }

    public MesNavegavel Mes { get; }
    public ObservableCollection<GraficoCardViewModel> Graficos { get; } = [];
    public ObservableCollection<LancamentoItem> Ultimos { get; } = [];

    [ObservableProperty] private decimal _recebimentosRealizado;
    [ObservableProperty] private decimal _recebimentosPrevisto;
    [ObservableProperty] private decimal _despesasRealizado;
    [ObservableProperty] private decimal _despesasPrevisto;
    [ObservableProperty] private decimal _saldoRealizado;
    [ObservableProperty] private decimal _saldoPrevisto;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemVencidas))]
    [NotifyPropertyChangedFor(nameof(TextoVencidas))]
    private int _qtdVencidas;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoVencidas))]
    private decimal _totalVencidas;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemAVencer))]
    [NotifyPropertyChangedFor(nameof(TextoAVencer))]
    private int _qtdAVencer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoAVencer))]
    private decimal _totalAVencer;

    public bool TemVencidas => QtdVencidas > 0;
    public bool TemAVencer => QtdAVencer > 0;
    public bool SemUltimos => Ultimos.Count == 0;

    public string TextoVencidas =>
        $"{QtdVencidas} {(QtdVencidas == 1 ? "conta vencida" : "contas vencidas")}, total {TotalVencidas:C2}.";

    public string TextoAVencer =>
        $"{QtdAVencer} {(QtdAVencer == 1 ? "conta vence" : "contas vencem")} nos próximos 7 dias, total {TotalAVencer:C2}.";

    private async void AoMudarMes(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MesNavegavel.Ano) or nameof(MesNavegavel.Mes))
            await CarregarAsync();
    }

    /// <summary>Recarrega tudo para o mês selecionado. Cargas antigas que terminam depois são descartadas.</summary>
    public async Task CarregarAsync()
    {
        var versao = ++_versaoCarga;
        var (ano, mes) = (Mes.Ano, Mes.Mes);

        var resumo = await _resumo.DoMesAsync(ano, mes);
        var alertas = await _resumo.AlertasAsync();
        var preferencias = (await _painel.ObterAsync()).Where(p => p.Visivel).ToList();
        var cards = new List<GraficoCardViewModel>();
        foreach (var p in preferencias)
        {
            try
            {
                cards.Add(await _fabrica.CriarAsync(p.TipoGrafico, ano, mes, p.Tamanho));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Falha ao carregar gráfico {p.TipoGrafico}: {ex}");
                RegistroErros.Gravar(ex);
                cards.Add(GraficoViewModelFactory.Falha(p.TipoGrafico, p.Tamanho));
            }
            if (versao != _versaoCarga) return;
        }
        if (versao != _versaoCarga) return;

        RecebimentosRealizado = resumo.Recebimentos.Realizado;
        RecebimentosPrevisto = resumo.Recebimentos.Previsto;
        DespesasRealizado = resumo.Despesas.Realizado;
        DespesasPrevisto = resumo.Despesas.Previsto;
        SaldoRealizado = resumo.Saldo.Realizado;
        SaldoPrevisto = resumo.Saldo.Previsto;

        QtdVencidas = alertas.QtdVencidas;
        TotalVencidas = alertas.TotalVencidas;
        QtdAVencer = alertas.QtdAVencer;
        TotalAVencer = alertas.TotalAVencer;

        var hoje = _relogio.Hoje;
        Ultimos.Clear();
        foreach (var l in resumo.Ultimos) Ultimos.Add(new LancamentoItem(l, hoje));
        OnPropertyChanged(nameof(SemUltimos));

        Graficos.Clear();
        foreach (var c in cards) Graficos.Add(c);
    }

    [RelayCommand]
    private void VerVencidas() => IrParaLancamentos(StatusFiltro.Vencidos);

    [RelayCommand]
    private void VerAVencer() => IrParaLancamentos(StatusFiltro.AVencer);

    private void IrParaLancamentos(StatusFiltro filtro)
    {
        // Primeiro navega, depois filtra: a tela de Lançamentos já existe e recebe a mensagem.
        _navegacao.IrParaLancamentos();
        WeakReferenceMessenger.Default.Send(new FiltrarLancamentosMensagem(filtro));
    }

    [RelayCommand]
    private async Task PersonalizarAsync()
    {
        var vm = _novoPersonalizar();
        await vm.CarregarAsync();
        if (await _dialogos.MostrarPersonalizarPainelAsync(vm)) await CarregarAsync();
    }
}
