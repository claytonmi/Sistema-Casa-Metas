using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.ViewModels.Graficos;
using Financas.Application.Painel;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;
using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels.Graficos;
using Financas.Mobile.Views;

namespace Financas.Mobile.ViewModels;

/// <summary>
/// Aba Início: cards do mês, alertas e gráficos. Usa os mesmos serviços do Windows (<see cref="ResumoService"/>,
/// <see cref="PainelService"/>, <see cref="GraficoViewModelFactory"/>); os textos e regras de tela ficam em
/// <see cref="InicioCelular"/> (testado). O banco é lido fora da thread da UI e nenhum comando deixa escapar exceção.
/// </summary>
public partial class InicioViewModel : ObservableObject
{
    private readonly ResumoService _resumo;
    private readonly PainelService _painel;
    private readonly GraficoViewModelFactory _fabrica;
    private readonly LancamentosViewModel _lancamentos;
    private readonly INavegacao _navegacao;
    private readonly Func<PersonalizarPainelViewModel> _novoPersonalizar;
    private readonly IFonteTemaGrafico _tema;

    private int _versaoCarga;
    private bool _ocupado;

    public InicioViewModel(
        ResumoService resumo, PainelService painel, GraficoViewModelFactory fabrica, SincronizacaoViewModel status,
        LancamentosViewModel lancamentos, IRelogio relogio, INavegacao navegacao, Func<PersonalizarPainelViewModel> novoPersonalizar,
        IFonteTemaGrafico tema)
    {
        (_resumo, _painel, _fabrica, _lancamentos, _navegacao, _novoPersonalizar, _tema) =
            (resumo, painel, fabrica, lancamentos, navegacao, novoPersonalizar, tema);
        Ano = relogio.Hoje.Year;
        Mes = relogio.Hoje.Month;
        TituloMes = LancamentosCelular.TituloMes(Ano, Mes);

        // Depois de cada sincronização (o aviso pode chegar fora da thread da UI).
        status.Sincronizou += (_, _) => Observar(_navegacao.NaUiAsync(() => _ = CarregarAsync()), "Inicio.Sincronizou");

        // Tema claro/escuro do sistema: refaz as cores dos gráficos (o evento chega na thread da UI).
        tema.Mudou += (_, _) =>
        {
            try
            {
                var atual = tema.Atual;
                foreach (var g in Graficos) g.AplicarTema(atual);
            }
            catch (Exception ex) { Registro.Erro(ex, "Inicio.Tema"); }
        };
    }

    public ObservableCollection<CardResumo> Cards { get; } = [];
    public ObservableCollection<GraficoCelular> Graficos { get; } = [];
    public IAsyncRelayCommand NovoLancamentoCommand => _lancamentos.NovoCommand;

    public int Ano { get; private set; }
    public int Mes { get; private set; }

    [ObservableProperty] public partial string TituloMes { get; set; } = "";
    [ObservableProperty] public partial bool Carregando { get; set; }

    [ObservableProperty] public partial string? TextoVencidas { get; set; }
    [ObservableProperty] public partial bool TemVencidas { get; set; }
    [ObservableProperty] public partial string? TextoAVencer { get; set; }
    [ObservableProperty] public partial bool TemAVencer { get; set; }
    [ObservableProperty] public partial bool TemAlertas { get; set; }
    /// <summary>O "·" entre as duas partes, só quando há as duas.</summary>
    [ObservableProperty] public partial bool TemSeparadorAlertas { get; set; }

    /// <summary>Estado vazio no lugar dos gráficos (mês sem valores ou nenhum gráfico escolhido).</summary>
    [ObservableProperty] public partial string? TextoEstado { get; set; }
    [ObservableProperty] public partial bool TemEstado { get; set; }

    [ObservableProperty] public partial string? Aviso { get; set; }
    [ObservableProperty] public partial bool TemAviso { get; set; }

    partial void OnAvisoChanged(string? value) => TemAviso = !string.IsNullOrEmpty(value);
    partial void OnTextoEstadoChanged(string? value) => TemEstado = !string.IsNullOrEmpty(value);

    private static void Observar(Task tarefa, string onde) =>
        tarefa.ContinueWith(t => Registro.Erro(t.Exception!, onde), CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    private sealed record Dados(ResumoMes Resumo, Alertas Alertas, EstadoGraficos Estado, List<GraficoCardViewModel> Graficos);

    /// <summary>
    /// Recarrega cards, alertas e gráficos do mês. Nunca lança. Cargas antigas que terminam depois são descartadas.
    /// Chamado na thread da UI; o banco e a montagem das séries rodam em outra thread.
    /// </summary>
    public async Task CarregarAsync()
    {
        var versao = ++_versaoCarga;
        var (ano, mes) = (Ano, Mes);
        Carregando = true;
        try
        {
            var dados = await Task.Run(() => LerAsync(ano, mes));
            if (versao != _versaoCarga) return;

            var tema = _tema.Atual;
            Cards.Clear();
            foreach (var c in InicioCelular.Cards(dados.Resumo))
            {
                if (c.Titulo == "Saldo") Cards.Insert(0, c);
                else Cards.Add(c);
            }

            TextoVencidas = InicioCelular.TextoVencidas(dados.Alertas.QtdVencidas);
            TemVencidas = TextoVencidas is not null;
            TextoAVencer = InicioCelular.TextoAVencer(dados.Alertas.QtdAVencer);
            TemAVencer = TextoAVencer is not null;
            TemAlertas = TemVencidas || TemAVencer;
            TemSeparadorAlertas = TemVencidas && TemAVencer;

            TextoEstado = InicioCelular.TextoEstado(dados.Estado);
            Graficos.Clear();
            foreach (var g in dados.Graficos) Graficos.Add(new GraficoCelular(g, tema));

            if (Aviso == SincronizadorCelular.MensagemErroInesperado) Aviso = null;
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Inicio.Carregar");
            if (versao == _versaoCarga) Aviso = SincronizadorCelular.MensagemErroInesperado;
        }
        finally
        {
            if (versao == _versaoCarga) Carregando = false;
        }
    }

    /// <summary>Fora da thread da UI. Um gráfico que falha vira cartão "Não foi possível…"; os demais seguem.</summary>
    private async Task<Dados> LerAsync(int ano, int mes)
    {
        var resumo = await _resumo.DoMesAsync(ano, mes);
        var alertas = await _resumo.AlertasAsync();
        var visiveis = InicioCelular.Mesclar(await _painel.ObterAsync()).Where(p => p.Visivel).ToList();
        var estado = InicioCelular.Estado(resumo, visiveis.Count);

        var graficos = new List<GraficoCardViewModel>();
        if (estado == EstadoGraficos.Graficos)
        {
            foreach (var p in visiveis)
            {
                try
                {
                    graficos.Add(await _fabrica.CriarAsync(p.Tipo, ano, mes, TamanhoGrafico.Inteiro));
                }
                catch (Exception ex)
                {
                    Registro.Erro(ex, $"Inicio.Grafico.{p.Tipo}");
                    graficos.Add(GraficoViewModelFactory.Falha(p.Tipo, TamanhoGrafico.Inteiro));
                }
            }
        }
        return new Dados(resumo, alertas, estado, graficos);
    }

    [RelayCommand]
    private Task MesAnteriorAsync() => DeslocarMesAsync(-1);

    [RelayCommand]
    private Task ProximoMesAsync() => DeslocarMesAsync(1);

    private async Task DeslocarMesAsync(int meses)
    {
        try
        {
            var d = new DateOnly(Ano, Mes, 1).AddMonths(meses);
            (Ano, Mes) = (d.Year, d.Month);
            TituloMes = LancamentosCelular.TituloMes(Ano, Mes);
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Inicio.Mes");
        }
        await CarregarAsync();
    }

    /// <summary>Alertas: aplicam o filtro na aba Lançamentos e trocam para ela (que recarrega ao aparecer).</summary>
    [RelayCommand]
    private Task VerVencidasAsync() => IrParaLancamentosAsync(FiltroLancamentos.Vencidos);

    [RelayCommand]
    private Task VerAVencerAsync() => IrParaLancamentosAsync(FiltroLancamentos.AVencer);

    private Task IrParaLancamentosAsync(FiltroLancamentos filtro) => ExecutarAsync("Inicio.Alerta", async () =>
    {
        await _lancamentos.AplicarFiltroAsync(filtro);
        await _navegacao.IrParaLancamentosAsync();
    });

    [RelayCommand]
    private Task PersonalizarAsync() => ExecutarAsync("Inicio.Personalizar", async () =>
    {
        var vm = _novoPersonalizar();
        await vm.CarregarAsync();
        // Ao voltar, o Início reaparece e recarrega (InicioPage.OnAppearing).
        await _navegacao.AbrirAsync(() => new PersonalizarPainelPage(vm));
    });

    /// <summary>Uma ação por vez; qualquer exceção vai para o log e vira o aviso genérico.</summary>
    private async Task ExecutarAsync(string onde, Func<Task> acao)
    {
        if (_ocupado) return;
        _ocupado = true;
        try
        {
            await acao();
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, onde);
            Aviso = SincronizadorCelular.MensagemErroInesperado;
        }
        finally
        {
            _ocupado = false;
        }
    }
}
