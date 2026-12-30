using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Financas.App.Infra;
using Financas.App.ViewModels;
using Financas.App.ViewModels.Graficos;
using Financas.App.Views;
using Financas.Application;
using Financas.Application.Categorias;
using Financas.Application.Lancamentos;
using Financas.Application.Painel;
using Financas.Application.Sincronizacao;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Financas.App.Tests;

/// <summary>"Contas pendentes" do Início: baixa em um clique, desfazer, diálogo de outra data/valor e erros.</summary>
[Collection(ColecaoWpf.Nome)]
public class InicioBaixaRapidaTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 15);

    private sealed class Relogio : IRelogio
    {
        public DateOnly Hoje => InicioBaixaRapidaTests.Hoje;
        public DateTime AgoraUtc => new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
    }

    private sealed class Navegacao : INavegacao { public void IrParaLancamentos() { } }

    private sealed class DialogosFalsos : IDialogos
    {
        public List<string> Erros { get; } = [];
        public Func<DarBaixaViewModel, Task<bool>> AoMostrarBaixa { get; set; } = _ => throw new NotSupportedException();

        public Task MostrarErroAsync(string msg) { Erros.Add(msg); return Task.CompletedTask; }
        public Task<bool> MostrarBaixaAsync(DarBaixaViewModel baixa) => AoMostrarBaixa(baixa);
        public Task<bool> ConfirmarAsync(string titulo, string msg) => throw new NotSupportedException();
        public Task<EscopoAlteracao?> PerguntarEscopoAsync() => throw new NotSupportedException();
        public Task<bool> MostrarFormularioAsync(LancamentoFormularioViewModel formulario) => throw new NotSupportedException();
        public Task<DateOnly?> PerguntarDataAsync(string titulo, string msg, DateOnly padrao) => throw new NotSupportedException();
        public Task<bool> MostrarPersonalizarPainelAsync(PersonalizarPainelViewModel painel) => throw new NotSupportedException();
        public Task<bool> MostrarCategoriaAsync(CategoriaFormularioViewModel formulario) => throw new NotSupportedException();
        public Task<bool> MostrarUsuarioAsync(UsuarioFormularioViewModel formulario) => throw new NotSupportedException();
        public Task<bool> MostrarConfigurarFamiliaAsync(ConfigurarFamiliaViewModel formulario) => throw new NotSupportedException();
        public Task<bool> MostrarAdicionarCelularAsync(AdicionarCelularViewModel adicionar) => throw new NotSupportedException();
        public string? EscolherArquivoParaSalvar(string titulo, string nomeSugerido, string filtro) => throw new NotSupportedException();
    }

    private sealed class Ambiente : IAsyncDisposable
    {
        private readonly string _pasta = Path.Combine(Path.GetTempPath(), "financas-teste-" + Guid.NewGuid().ToString("N"));
        private readonly TemaGraficoWpf _fonte = new();
        private ServiceProvider _sp = null!;
        public DialogosFalsos Dialogos { get; } = new();
        public LancamentoService Lancamentos => _sp.GetRequiredService<LancamentoService>();
        public InicioViewModel Vm { get; private set; } = null!;

        public static async Task<Ambiente> CriarAsync()
        {
            var a = new Ambiente();
            var caminho = Path.Combine(a._pasta, "financas.db");
            var relogio = new Relogio();
            await new DbInicializador(caminho, PapelBanco.Pc, relogio).InicializarAsync();
            var s = new ServiceCollection();
            s.AddSingleton<IRelogio>(relogio);
            s.AddInfraestrutura(caminho, PapelBanco.Pc);
            s.AddAplicacao();
            var sp = a._sp = s.BuildServiceProvider();
            await sp.GetRequiredService<UsuarioAtualService>().CarregarAsync();
            a.Vm = new InicioViewModel(sp.GetRequiredService<ResumoService>(), sp.GetRequiredService<PainelService>(),
                new GraficoViewModelFactory(sp.GetRequiredService<GraficosService>(), a._fonte), new MesNavegavel(relogio),
                relogio, a.Dialogos, new Navegacao(), () => throw new NotSupportedException(),
                sp.GetRequiredService<DispositivoService>(), sp.GetRequiredService<UsuarioService>(), a._fonte,
                a.Lancamentos, () => new DarBaixaViewModel(a.Lancamentos, relogio));
            return a;
        }

        public async Task<Guid> CriarAsync(string descricao, decimal valor, DateOnly vencimento,
            TipoLancamento tipo = TipoLancamento.Despesa)
        {
            var categoria = (await _sp.GetRequiredService<CategoriaService>().TodasAsync()).First(c => c.Tipo == tipo).Id;
            return await Lancamentos.CriarAsync(new NovoLancamento(tipo, descricao, valor, categoria, vencimento, TipoRepeticao.Unico));
        }

        public async ValueTask DisposeAsync()
        {
            _fonte.Dispose();
            await _sp.DisposeAsync();
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(_pasta, recursive: true); } catch (IOException) { }
        }
    }

    private static void Testar(Func<Ambiente, Task> teste) => TelaWpf.EmSta(async () =>
    {
        await using var amb = await Ambiente.CriarAsync();
        await teste(amb);
    }, recursosWpfUi: true);

    [Fact]
    public void Lista_vencidas_de_qualquer_mes_e_as_dos_proximos_7_dias() => Testar(async amb =>
    {
        await amb.CriarAsync("Daqui a 7", 1m, Hoje.AddDays(7));
        await amb.CriarAsync("Daqui a 8", 1m, Hoje.AddDays(8));
        await amb.CriarAsync("Mês passado", 1m, new DateOnly(2026, 11, 3));
        await amb.CriarAsync("Hoje", 1m, Hoje);
        await amb.Vm.CarregarAsync();

        Assert.Equal(["Mês passado", "Hoje", "Daqui a 7"], amb.Vm.Pendentes.Select(p => p.Descricao));
        Assert.Null(amb.Vm.TextoMaisPendentes);
    });

    [Fact]
    public void Um_clique_paga_hoje_pelo_valor_previsto_e_desfazer_volta_a_pendente() => Testar(async amb =>
    {
        var id = await amb.CriarAsync("Luz", 120.50m, new DateOnly(2026, 12, 10));
        var vm = amb.Vm;
        await vm.CarregarAsync();

        await vm.BaixaRapidaCommand.ExecuteAsync(vm.Pendentes.Single());

        var pago = (await amb.Lancamentos.ObterAsync(id))!;
        Assert.Equal((StatusLancamento.Pago, Hoje, 120.50m), (pago.Status, pago.DataPagamento!.Value, pago.ValorPago!.Value));
        Assert.True(vm.SemPendentes);
        Assert.False(vm.TemVencidas);
        Assert.Equal(120.50m, vm.DespesasRealizado);
        Assert.Contains("Luz", vm.TextoUltimaBaixa);

        await vm.DesfazerBaixaCommand.ExecuteAsync(null);

        Assert.Equal(StatusLancamento.Pendente, (await amb.Lancamentos.ObterAsync(id))!.Status);
        Assert.Equal("Luz", vm.Pendentes.Single().Descricao);
        Assert.Equal(0m, vm.DespesasRealizado);
        Assert.False(vm.TemUltimaBaixa);
    });

    [Fact]
    public void Limita_a_lista_e_a_proxima_entra_depois_da_baixa() => Testar(async amb =>
    {
        for (var i = 0; i < InicioViewModel.MaximoPendentes + 1; i++)
            await amb.CriarAsync($"Conta {i}", 10m, new DateOnly(2026, 12, 1 + i));
        var vm = amb.Vm;
        await vm.CarregarAsync();
        Assert.Equal(InicioViewModel.MaximoPendentes, vm.Pendentes.Count);
        Assert.Equal("Mostrando 8 de 9", vm.TextoMaisPendentes);

        await vm.BaixaRapidaCommand.ExecuteAsync(vm.Pendentes[0]);

        Assert.Equal("Conta 8", vm.Pendentes[^1].Descricao);
        Assert.False(vm.TemMaisPendentes);
    });

    [Fact]
    public void Conta_ja_paga_pelo_celular_mostra_erro_atualiza_e_nao_oferece_desfazer() => Testar(async amb =>
    {
        var id = await amb.CriarAsync("Água", 80m, Hoje);
        var vm = amb.Vm;
        await vm.CarregarAsync();
        await amb.Lancamentos.DarBaixaAsync(id, Hoje.AddDays(-1), 75m);

        await vm.BaixaRapidaCommand.ExecuteAsync(vm.Pendentes.Single());

        Assert.Single(amb.Dialogos.Erros);
        Assert.True(vm.SemPendentes);
        Assert.False(vm.TemUltimaBaixa);
        Assert.Equal(75m, (await amb.Lancamentos.ObterAsync(id))!.ValorPago);
    });

    [Fact]
    public void Outra_data_ou_valor_usa_o_dialogo_de_baixa() => Testar(async amb =>
    {
        var id = await amb.CriarAsync("Internet", 100m, new DateOnly(2026, 12, 10));
        amb.Dialogos.AoMostrarBaixa = async baixa =>
        {
            baixa.Data = new DateTime(2026, 12, 12);
            baixa.ValorTexto = "103,20";
            await baixa.SalvarCommand.ExecuteAsync(null);
            return true;
        };
        await amb.Vm.CarregarAsync();

        await amb.Vm.BaixaDetalhadaCommand.ExecuteAsync(amb.Vm.Pendentes.Single());

        var pago = (await amb.Lancamentos.ObterAsync(id))!;
        Assert.Equal((new DateOnly(2026, 12, 12), 103.20m), (pago.DataPagamento!.Value, pago.ValorPago!.Value));
        Assert.True(amb.Vm.SemPendentes);
    });

    [Fact]
    public void Botao_da_linha_na_tela_da_baixa() => Testar(async amb =>
    {
        await amb.CriarAsync("Luz", 120.50m, new DateOnly(2026, 12, 10));
        await amb.CriarAsync("Aluguel de temporada", 1_900m, new DateOnly(2026, 12, 18), TipoLancamento.Recebimento);
        var pagina = new InicioPage(amb.Vm);
        var janela = new Window
        {
            Width = 1100, Height = 800, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Content = new Wpf.Ui.Controls.NavigationViewContentPresenter { Content = pagina },
        };
        janela.SetResourceReference(Control.BackgroundProperty, "ApplicationBackgroundBrush");
        janela.Show();
        List<Wpf.Ui.Controls.Button> Botoes(string texto) => Descendentes(pagina).OfType<Wpf.Ui.Controls.Button>()
            .Where(b => b.IsVisible && Equals(b.Content, texto)).ToList();

        await EsperarAsync(() => Botoes("Marcar como pago").Count == 1 && Botoes("Marcar como recebido").Count == 1);
        Assert.Equal(2, Botoes("Ver lançamentos").Count); // vencidas e a vencer
        Fotografar(janela, "antes");
        var botao = Botoes("Marcar como pago").Single();
        Assert.True(botao.Command.CanExecute(botao.CommandParameter));
        botao.Command.Execute(botao.CommandParameter);

        await EsperarAsync(() => Botoes("Desfazer").Count == 1 && Botoes("Marcar como pago").Count == 0);
        Fotografar(janela, "depois");
        Assert.Equal("Aluguel de temporada", amb.Vm.Pendentes.Single().Descricao);
    });

    /// <summary>Grava a tela em PNG só quando FINANCAS_FOTOS aponta uma pasta (conferência visual).</summary>
    private static void Fotografar(Window janela, string nome)
    {
        if (Environment.GetEnvironmentVariable("FINANCAS_FOTOS") is not { Length: > 0 } pasta) return;
        janela.UpdateLayout();
        var foto = new RenderTargetBitmap((int)janela.ActualWidth, (int)janela.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        foto.Render(janela);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(foto));
        using var arquivo = File.Create(Path.Combine(pasta, $"inicio-{nome}.png"));
        png.Save(arquivo);
    }

    private static IEnumerable<DependencyObject> Descendentes(DependencyObject raiz)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            yield return filho;
            foreach (var d in Descendentes(filho)) yield return d;
        }
    }

    private static async Task EsperarAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 400 && !condicao(); i++)
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.True(condicao(), "a tela não chegou ao estado esperado");
    }
}
