using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
using LiveChartsCore.SkiaSharpView.WPF;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Appearance;

namespace Financas.App.Tests;

/// <summary>
/// Início com o view model real sobre um banco temporário, no tema escuro e trocando para o claro com a tela aberta:
/// gráficos sem o retângulo branco do LiveCharts, cores dos cartões vindas do tema do WPF-UI e textos legíveis.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public class InicioTemaTests
{
    private sealed class Relogio : IRelogio
    {
        public DateOnly Hoje => new(2026, 12, 15);
        public DateTime AgoraUtc => new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
    }

    private sealed class Navegacao : INavegacao { public void IrParaLancamentos() { } }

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
        for (var i = 0; i < 300 && !condicao(); i++)
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.True(condicao(), "a tela não chegou ao estado esperado");
    }

    [Fact]
    public void Graficos_seguem_o_tema_escuro_e_trocam_para_o_claro_com_a_tela_aberta() => TelaWpf.EmSta(async () =>
    {
        var pasta = Path.Combine(Path.GetTempPath(), "financas-teste-" + Guid.NewGuid().ToString("N"));
        var caminho = Path.Combine(pasta, "financas.db");
        var relogio = new Relogio();
        await new DbInicializador(caminho, PapelBanco.Pc, relogio).InicializarAsync();
        var s = new ServiceCollection();
        s.AddSingleton<IRelogio>(relogio);
        s.AddInfraestrutura(caminho, PapelBanco.Pc);
        s.AddAplicacao();
        var sp = s.BuildServiceProvider();
        Window? janela = null;
        try
        {
            await sp.GetRequiredService<UsuarioAtualService>().CarregarAsync();
            var categorias = await sp.GetRequiredService<CategoriaService>().TodasAsync();
            var lancamentos = sp.GetRequiredService<LancamentoService>();
            var despesas = categorias.Where(c => c.Tipo == TipoLancamento.Despesa).Take(3).ToList();
            var recebimento = categorias.First(c => c.Tipo == TipoLancamento.Recebimento);
            await lancamentos.CriarAsync(new NovoLancamento(TipoLancamento.Recebimento, "Salário", 5000m, recebimento.Id,
                new DateOnly(2026, 12, 5), TipoRepeticao.Unico));
            for (var i = 0; i < despesas.Count; i++)
                await lancamentos.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, $"Conta {i}", 300m * (i + 1),
                    despesas[i].Id, new DateOnly(2026, 12, 10 + i), TipoRepeticao.Unico));

            using var fonte = new TemaGraficoWpf(); // desinscreve do ApplicationThemeManager.Changed (estático) no fim
            var vm = new InicioViewModel(sp.GetRequiredService<ResumoService>(), sp.GetRequiredService<PainelService>(),
                new GraficoViewModelFactory(sp.GetRequiredService<GraficosService>(), fonte), new MesNavegavel(relogio),
                relogio, null!, new Navegacao(), () => throw new NotSupportedException(),
                sp.GetRequiredService<DispositivoService>(), sp.GetRequiredService<UsuarioService>(), fonte,
                sp.GetRequiredService<LancamentoService>(), () => throw new NotSupportedException());
            var pagina = new InicioPage(vm);
            janela = new System.Windows.Window
            {
                Width = 1300, Height = 900, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Content = new Wpf.Ui.Controls.NavigationViewContentPresenter { Content = pagina },
            };
            janela.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ApplicationBackgroundBrush");
            janela.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextFillColorPrimaryBrush");
            janela.Show();

            List<FrameworkElement> Graficos() => Descendentes(pagina)
                .Where(d => d is PieChart or CartesianChart).Cast<FrameworkElement>().Where(g => g.IsLoaded).ToList();
            await EsperarAsync(() => vm.Graficos.Count > 0 && Graficos().Count == vm.Graficos.Count(g => g.TemDados));
            var rosca = Descendentes(pagina).OfType<PieChart>().First();

            void Conferir(bool escuro, string quando)
            {
                var esperado = TemaGraficoWpf.Ler(System.Windows.Application.Current);
                Assert.Equal(escuro, esperado.EhEscuro);
                foreach (var g in Graficos())
                {
                    // Fundo do gráfico transparente: o cartão aparece por trás (antes era um retângulo branco).
                    var fundo = Assert.IsType<SolidColorBrush>(g.GetValue(System.Windows.Controls.Control.BackgroundProperty));
                    Assert.Equal(0, fundo.Color.A);
                }
                foreach (var card in vm.Graficos)
                {
                    Assert.Equal(esperado, card.Tema);
                    Assert.Equal(esperado.Texto, card.PincelTexto!.Color);
                }
                // A cor de cartão usada para separar as fatias é a que aparece atrás do gráfico.
                var atras = CoresTela.FundoEfetivo(rosca);
                var cartao = esperado.FundoCartao;
                Assert.True(Math.Abs(atras.R - cartao.Red) <= 3 && Math.Abs(atras.G - cartao.Green) <= 3 && Math.Abs(atras.B - cartao.Blue) <= 3,
                    $"{quando}: cartão {atras} x tema {cartao}");
                Assert.Equal(escuro, CoresTela.Luminancia(atras) < 0.2);
                // Total no centro da rosca e legenda legíveis.
                var cartaoRosca = (FrameworkElement)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(rosca)); // PainelRosca
                var centro = Descendentes(cartaoRosca).OfType<TextBlock>().First(t => t.Text == "R$ 1.800,00");
                CoresTela.AssertLegivel(centro, $"{quando}: total da rosca");
                var legenda = Descendentes(cartaoRosca).OfType<TextBlock>().First(t => t.Text == despesas[0].Nome);
                CoresTela.AssertLegivel(legenda, $"{quando}: legenda");
            }

            Conferir(true, "escuro");

            var avisos = 0;
            fonte.Mudou += (_, _) => avisos++;
            ApplicationThemeManager.Apply(ApplicationTheme.Light, Wpf.Ui.Controls.WindowBackdropType.None, false);
            await EsperarAsync(() => avisos == 1);
            Conferir(false, "trocado para claro");

            ApplicationThemeManager.Apply(ApplicationTheme.Dark, Wpf.Ui.Controls.WindowBackdropType.None, false);
            await EsperarAsync(() => avisos == 2);
            Conferir(true, "de volta ao escuro");
        }
        finally
        {
            janela?.Close();
            ApplicationThemeManager.Apply(ApplicationTheme.Light, Wpf.Ui.Controls.WindowBackdropType.None, false);
            await sp.DisposeAsync();
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(pasta, recursive: true); } catch (IOException) { }
        }
    }, recursosWpfUi: true, ApplicationTheme.Dark);
}
