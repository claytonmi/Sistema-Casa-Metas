using System.Globalization;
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
using Wpf.Ui.Abstractions;
using NavigationView = Wpf.Ui.Controls.NavigationView;
using NavigationViewBackButtonVisible = Wpf.Ui.Controls.NavigationViewBackButtonVisible;
using NavigationViewItem = Wpf.Ui.Controls.NavigationViewItem;
using NavigationViewPaneDisplayMode = Wpf.Ui.Controls.NavigationViewPaneDisplayMode;

namespace Financas.App.Tests;

/// <summary>
/// Legenda das roscas do Início na janela mais estreita permitida (MinWidth 1100), com o menu lateral aberto, nomes de
/// categoria longos e valores grandes: valor e percentual de cada fatia aparecem inteiros dentro do cartão, tanto no
/// cartão "Metade" (legenda desce para baixo da rosca) quanto no "Inteiro" (legenda ao lado).
/// </summary>
[Collection(ColecaoWpf.Nome)]
public class InicioLayoutRoscaTests
{
    public const double LarguraMinimaJanela = 1100; // MainWindow.MinWidth

    private sealed class Relogio : IRelogio
    {
        public DateOnly Hoje => new(2026, 12, 15);
        public DateTime AgoraUtc => new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
    }

    private sealed class Navegacao : INavegacao { public void IrParaLancamentos() { } }

    private sealed class Paginas(object pagina) : INavigationViewPageProvider
    {
        public object? GetPage(Type pageType) => pagina;
    }

    [Theory]
    [InlineData(TamanhoGrafico.Metade, true)]
    [InlineData(TamanhoGrafico.Inteiro, false)]
    public void Valor_e_percentual_da_legenda_cabem_no_cartao_na_janela_minima(TamanhoGrafico tamanho, bool legendaEmbaixo) =>
        TelaWpf.EmSta(async () =>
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
            await PrepararDadosAsync(sp, tamanho);

            using var fonte = new TemaGraficoWpf();
            var vm = new InicioViewModel(sp.GetRequiredService<ResumoService>(), sp.GetRequiredService<PainelService>(),
                new GraficoViewModelFactory(sp.GetRequiredService<GraficosService>(), fonte), new MesNavegavel(relogio),
                relogio, null!, new Navegacao(), () => throw new NotSupportedException(),
                sp.GetRequiredService<DispositivoService>(), sp.GetRequiredService<UsuarioService>(), fonte,
                sp.GetRequiredService<LancamentoService>(), () => throw new NotSupportedException());
            var pagina = new InicioPage(vm);

            // Como na MainWindow: NavigationView com o menu à esquerda, aberto.
            var navegacao = new NavigationView
            {
                PaneDisplayMode = NavigationViewPaneDisplayMode.Left, IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
                IsPaneOpen = true,
            };
            foreach (var nome in new[] { "Início", "Lançamentos", "Categorias", "Configurações" })
                navegacao.MenuItems.Add(new NavigationViewItem { Content = nome, TargetPageType = typeof(InicioPage) });
            navegacao.SetPageProviderService(new Paginas(pagina));
            janela = new Window
            {
                Width = LarguraMinimaJanela, Height = 800, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual, Content = navegacao,
            };
            janela.SetResourceReference(Control.BackgroundProperty, "ApplicationBackgroundBrush");
            janela.SetResourceReference(Control.ForegroundProperty, "TextFillColorPrimaryBrush");
            janela.Show();
            navegacao.Navigate(typeof(InicioPage));

            List<PainelRosca> Roscas() => Descendentes(pagina).OfType<PainelRosca>().Where(p => p.IsLoaded).ToList();
            await EsperarAsync(() => vm.Graficos.Count(g => g.MostrarRosca) is > 0 and var n && Roscas().Count == n
                && Roscas().All(r => Descendentes(r).OfType<TextBlock>().Any(t => t.Text.EndsWith('%'))));
            janela.UpdateLayout();
            Assert.True(navegacao.IsPaneOpen);

            var roscas = Roscas();
            Assert.Equal(3, roscas.Count); // despesas e recebimentos por categoria, recebimentos x despesas
            foreach (var painel in roscas)
            {
                var cartao = Ancestrais(painel).OfType<Border>().First(b => b.CornerRadius.TopLeft == 8);
                var titulo = ((GraficoCardViewModel)painel.DataContext).Titulo;
                Assert.Equal(legendaEmbaixo, painel.LegendaEmbaixo);
                // A rosca nunca fica estreita demais com a legenda ao lado.
                var rosca = (FrameworkElement)VisualTreeHelper.GetChild(painel, 0);
                Assert.True(rosca.ActualWidth >= PainelRosca.LarguraMinimaRosca - 0.5, $"{titulo}: rosca com {rosca.ActualWidth}");

                var conteudo = new Rect(cartao.Padding.Left, cartao.Padding.Top,
                    cartao.ActualWidth - cartao.Padding.Left - cartao.Padding.Right,
                    cartao.ActualHeight - cartao.Padding.Top - cartao.Padding.Bottom);
                var linhas = Descendentes(painel).OfType<Grid>().Where(g => g.ColumnDefinitions.Count == 4).ToList();
                Assert.NotEmpty(linhas);
                foreach (var linha in linhas)
                {
                    // Nome: pode encolher, mas com reticências (medido na largura da coluna), nunca cortado seco.
                    var nome = linha.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 1);
                    Assert.True(nome.DesiredSize.Width <= linha.ColumnDefinitions[1].ActualWidth + 0.5,
                        $"{titulo}: nome '{nome.Text}' cortado sem reticências");
                    // Colunas 2 e 3: valor e percentual, que não podem ser cortados nem sair do cartão.
                    foreach (var texto in linha.Children.OfType<TextBlock>().Where(t => Grid.GetColumn(t) >= 2))
                    {
                        var caixa = texto.TransformToAncestor(cartao).TransformBounds(new Rect(texto.RenderSize));
                        Assert.True(conteudo.Left - 0.5 <= caixa.Left && caixa.Right <= conteudo.Right + 0.5
                            && conteudo.Top - 0.5 <= caixa.Top && caixa.Bottom <= conteudo.Bottom + 0.5,
                            $"{titulo}: '{texto.Text}' em {caixa} fora de {conteudo}");
                        var coluna = linha.ColumnDefinitions[Grid.GetColumn(texto)].ActualWidth;
                        var natural = LarguraNatural(texto);
                        Assert.True(texto.ActualWidth + 0.5 >= natural && coluna + 0.5 >= natural + texto.Margin.Left + texto.Margin.Right,
                            $"{titulo}: '{texto.Text}' cortado (texto {texto.ActualWidth}, coluna {coluna}, precisa {natural})");
                    }
                }
            }
        }
        finally
        {
            janela?.Close();
            await sp.DisposeAsync();
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(pasta, recursive: true); } catch (IOException) { }
        }
    }, recursosWpfUi: true, Wpf.Ui.Appearance.ApplicationTheme.Light);

    /// <summary>
    /// Oito categorias de despesa com nomes longos e valores na casa das dezenas de milhares (a legenda mais larga
    /// possível antes de virar "Demais"), um recebimento grande e as roscas no <paramref name="tamanho"/> pedido.
    /// </summary>
    internal static async Task PrepararDadosAsync(IServiceProvider sp, TamanhoGrafico tamanho)
    {
        var categorias = sp.GetRequiredService<CategoriaService>();
        var lancamentos = sp.GetRequiredService<LancamentoService>();
        var recebimento = (await categorias.TodasAsync()).First(c => c.Tipo == TipoLancamento.Recebimento);
        await categorias.AtualizarAsync(recebimento.Id, "Salário e participação nos lucros da empresa", recebimento.Cor);
        var salario = await lancamentos.CriarAsync(new NovoLancamento(TipoLancamento.Recebimento, "Salário", 98_765.43m, recebimento.Id,
            new DateOnly(2026, 12, 5), TipoRepeticao.Unico));
        await lancamentos.DarBaixaAsync(salario, new DateOnly(2026, 12, 5), 98_765.43m); // pago: entra no "Recebimentos x Despesas"
        string[] nomes =
        [
            "Supermercado e hortifrúti do bairro", "Manutenção do carro e combustível", "Escola, material e uniforme das crianças",
            "Plano de saúde e farmácia da família", "Condomínio, IPTU e taxas da casa", "Viagens de férias e passeios",
            "Assinaturas de streaming e internet", "Presentes de aniversário e Natal",
        ];
        for (var i = 0; i < nomes.Length; i++)
        {
            var id = await categorias.CriarAsync(nomes[i], TipoLancamento.Despesa, $"#{0x30 + i * 20:X2}6090");
            var conta = await lancamentos.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, $"Conta {i}", 12_345.67m - i * 1_111m, id,
                new DateOnly(2026, 12, 6 + i), TipoRepeticao.Unico));
            await lancamentos.DarBaixaAsync(conta, new DateOnly(2026, 12, 6 + i), 12_345.67m - i * 1_111m);
        }
        var painel = sp.GetRequiredService<PainelService>();
        var itens = await painel.ObterAsync();
        foreach (var p in itens)
        {
            p.Visivel = p.TipoGrafico is TipoGrafico.DespesasPorCategoria or TipoGrafico.RecebimentosPorCategoria
                or TipoGrafico.RecebimentosXDespesas or TipoGrafico.RecebidoXGasto;
            p.Tamanho = tamanho;
        }
        await painel.SalvarAsync(itens);
    }

    private static double LarguraNatural(TextBlock t) => new FormattedText(t.Text, CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize,
        Brushes.Black, VisualTreeHelper.GetDpi(t).PixelsPerDip).WidthIncludingTrailingWhitespace;

    private static IEnumerable<DependencyObject> Descendentes(DependencyObject raiz)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            yield return filho;
            foreach (var d in Descendentes(filho)) yield return d;
        }
    }

    private static IEnumerable<DependencyObject> Ancestrais(DependencyObject d)
    {
        for (var p = VisualTreeHelper.GetParent(d); p is not null; p = VisualTreeHelper.GetParent(p)) yield return p;
    }

    private static async Task EsperarAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 400 && !condicao(); i++)
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.True(condicao(), "a tela não chegou ao estado esperado");
    }
}
