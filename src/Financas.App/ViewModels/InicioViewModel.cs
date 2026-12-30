using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Financas.App.Infra;
using Financas.App.Mensagens;
using Financas.App.ViewModels.Graficos;
using Financas.Application;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Application.Lancamentos;
using Financas.Application.Painel;
using Financas.Application.Usuarios;

namespace Financas.App.ViewModels;

public partial class InicioViewModel : ObservableObject
{
    private static readonly CultureInfo PtBr = new("pt-BR");
    private readonly ResumoService _resumo;
    private readonly PainelService _painel;
    private readonly GraficoViewModelFactory _fabrica;
    private readonly IRelogio _relogio;
    private readonly IDialogos _dialogos;
    private readonly INavegacao _navegacao;
    private readonly Func<PersonalizarPainelViewModel> _novoPersonalizar;
    private readonly DispositivoService _dispositivos;
    private readonly UsuarioService _usuarios;
    private readonly IFonteTemaGrafico _tema;
    private readonly LancamentoService _lancamentos;
    private readonly Func<DarBaixaViewModel> _novaBaixa;
    private int _versaoCarga;
    private Guid? _idUltimaBaixa;

    /// <summary>Máximo de linhas em "Contas pendentes"; ao dar baixa, as seguintes entram na lista.</summary>
    public const int MaximoPendentes = 8;

    public InicioViewModel(
        ResumoService resumo, PainelService painel, GraficoViewModelFactory fabrica,
        MesNavegavel mes, IRelogio relogio, IDialogos dialogos, INavegacao navegacao,
        Func<PersonalizarPainelViewModel> novoPersonalizar, DispositivoService dispositivos, UsuarioService usuarios,
        IFonteTemaGrafico tema, LancamentoService lancamentos, Func<DarBaixaViewModel> novaBaixa)
    {
        _lancamentos = lancamentos;
        _novaBaixa = novaBaixa;
        _dispositivos = dispositivos;
        _usuarios = usuarios;
        _tema = tema;
        _resumo = resumo;
        _painel = painel;
        _fabrica = fabrica;
        Mes = mes;
        _relogio = relogio;
        _dialogos = dialogos;
        _navegacao = navegacao;
        _novoPersonalizar = novoPersonalizar;
        Mes.PropertyChanged += AoMudarMes;
        // Tema trocado nas Configurações ou pelo sistema: os gráficos na tela trocam as cores na hora.
        tema.Mudou += (_, _) =>
        {
            var atual = tema.Atual;
            foreach (var g in Graficos) g.AplicarTema(atual);
        };
    }

    public MesNavegavel Mes { get; }
    public ObservableCollection<GraficoCardViewModel> Graficos { get; } = [];
    public ObservableCollection<LancamentoItem> Ultimos { get; } = [];
    /// <summary>Vencidas e a vencer em 7 dias, de qualquer mês (as mesmas dos alertas), da mais antiga para a mais nova.</summary>
    public ObservableCollection<LancamentoItem> Pendentes { get; } = [];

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
    public bool SemPendentes => Pendentes.Count == 0;

    /// <summary>"Mostrando 8 de 12"; null quando todas cabem na lista.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMaisPendentes))]
    private string? _textoMaisPendentes;

    public bool TemMaisPendentes => TextoMaisPendentes is not null;

    /// <summary>Confirmação da última baixa rápida, com "Desfazer"; null = nada a desfazer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemUltimaBaixa))]
    private string? _textoUltimaBaixa;

    public bool TemUltimaBaixa => TextoUltimaBaixa is not null;

    /// <summary>"Celulares: Clayton — hoje 19:42 · Esposa — nunca"; null sem celular vinculado (a linha some).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemCelulares))]
    private string? _textoCelulares;

    public bool TemCelulares => TextoCelulares is not null;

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
        var celulares = await MontarTextoCelularesAsync();
        var alertas = await _resumo.AlertasAsync();
        List<Lancamento> pendentes = [.. await _lancamentos.VencidosAsync(), .. await _lancamentos.AVencerAsync()];
        // Mesclado com o catálogo: gráfico novo de uma versão mais nova aparece no fim, visível, num painel já salvo.
        var preferencias = PainelPadrao.Mesclar(await _painel.ObterAsync()).Where(p => p.Visivel).ToList();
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
        Pendentes.Clear();
        foreach (var l in pendentes.Take(MaximoPendentes)) Pendentes.Add(new LancamentoItem(l, hoje));
        OnPropertyChanged(nameof(SemPendentes));
        TextoMaisPendentes = pendentes.Count > MaximoPendentes ? $"Mostrando {MaximoPendentes} de {pendentes.Count}" : null;
        TextoCelulares = celulares;

        // Cores do tema de agora: se o tema mudou enquanto os gráficos carregavam, os cartões novos (montados com o
        // tema antigo) não receberam o aviso de Mudou, que só alcança os que já estavam na tela.
        var atual = _tema.Atual;
        Graficos.Clear();
        foreach (var c in cards)
        {
            c.AplicarTema(atual);
            Graficos.Add(c);
        }
    }

    /// <summary>
    /// Um item por celular vinculado, com o nome do usuário (e o do aparelho quando o usuário tem mais de um) e a
    /// última sincronização em hora local: "hoje 19:42", "ontem 08:10", "28/11/2026 21:00" ou "nunca".
    /// </summary>
    private async Task<string?> MontarTextoCelularesAsync()
    {
        var lista = await _dispositivos.TodosAsync();
        if (lista.Count == 0) return null;

        var nomes = (await _usuarios.TodosAsync(true)).ToDictionary(u => u.Id, u => u.Nome);
        var porUsuario = lista.GroupBy(d => d.UsuarioId).ToDictionary(g => g.Key, g => g.Count());
        var hoje = _relogio.Hoje;

        var itens = lista
            .OrderBy(d => nomes.GetValueOrDefault(d.UsuarioId, ""))
            .ThenBy(d => d.VinculadoEm)
            .Select(d =>
            {
                var nome = nomes.GetValueOrDefault(d.UsuarioId, "");
                if (porUsuario[d.UsuarioId] > 1) nome += $" ({d.Nome})";
                return $"{nome} — {QuandoSincronizou(d.UltimaSincronizacao, hoje)}";
            });
        return "Celulares: " + string.Join(" · ", itens);
    }

    private static string QuandoSincronizou(DateTime? utc, DateOnly hoje)
    {
        if (utc is not { } u) return "nunca";
        var local = DateTime.SpecifyKind(u, DateTimeKind.Utc).ToLocalTime();
        var dia = DateOnly.FromDateTime(local);
        var hora = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (dia == hoje) return $"hoje {hora}";
        if (dia == hoje.AddDays(-1)) return $"ontem {hora}";
        return local.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    // ---- Baixa rápida ----

    /// <summary>Um clique: paga hoje, pelo valor previsto. "Desfazer" cobre o clique errado, por isso não pergunta antes.</summary>
    [RelayCommand]
    private Task BaixaRapidaAsync(LancamentoItem item) => ExecutarAsync(async () =>
    {
        EsquecerUltimaBaixa();
        await _lancamentos.DarBaixaAsync(item.Id, _relogio.Hoje, item.Valor);
        _idUltimaBaixa = item.Id;
        TextoUltimaBaixa = $"\"{item.Descricao}\" — {item.Valor.ToString("C2", PtBr)}, " +
            $"{(item.Tipo == TipoLancamento.Recebimento ? "recebido" : "pago")} hoje.";
        await CarregarAsync();
    });

    /// <summary>Paga em outra data ou por outro valor (juros, desconto): abre o diálogo de baixa.</summary>
    [RelayCommand]
    private Task BaixaDetalhadaAsync(LancamentoItem item) => ExecutarAsync(async () =>
    {
        var baixa = _novaBaixa();
        baixa.Preparar(item);
        if (!await _dialogos.MostrarBaixaAsync(baixa)) return;
        EsquecerUltimaBaixa();
        await CarregarAsync();
    });

    [RelayCommand]
    private Task DesfazerBaixaAsync() => ExecutarAsync(async () =>
    {
        if (_idUltimaBaixa is not { } id) return;
        EsquecerUltimaBaixa();
        await _lancamentos.EstornarAsync(id);
        await CarregarAsync();
    });

    /// <summary>Some com o aviso de "Desfazer" (nova baixa, ou volta ao Início depois de passar por outra tela).</summary>
    public void EsquecerUltimaBaixa()
    {
        _idUltimaBaixa = null;
        TextoUltimaBaixa = null;
    }

    /// <summary>Erro vira diálogo e a tela é recarregada: a conta pode ter sido paga ou excluída pelo celular.</summary>
    private async Task ExecutarAsync(Func<Task> acao)
    {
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
