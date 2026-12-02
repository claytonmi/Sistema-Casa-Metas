using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Financas.App.Infra;
using Wpf.Ui.Controls;

namespace Financas.App.Tests;

/// <summary>
/// Reproduz a rolagem das páginas dentro do NavigationView real do WPF-UI 4.3.0. O NavigationViewContentPresenter
/// embrulha a página num DynamicScrollViewer próprio sempre que ScrollViewer.CanContentScroll da página é True (o
/// WPF-UI muda o padrão de Page para True). Com o ScrollViewer da própria página dentro dele, o da página recebe altura
/// infinita, nunca rola, mas marca a roda como tratada — e o de fora (cuja barra o usuário arrasta) nunca a recebe.
/// </summary>
public class RolagemNavigationViewTests
{
    private static void EmSta(Action acao)
    {
        Exception? erro = null;
        var t = new Thread(() => { try { acao(); } catch (Exception e) { erro = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (erro is not null) throw erro;
    }

    /// <summary>Mesma estrutura das páginas Início/Categorias/Configurações: Page → ScrollViewer → StackPanel alto,
    /// com um "gráfico" que engole a roda (como o LiveCharts) e usa RolagemRepassada.</summary>
    public abstract class PaginaDeTeste : Page
    {
        public Border Cartao { get; } = new() { Height = 300, Name = "Cartao" };
        public Border Grafico { get; } = new() { Height = 280, Name = "Grafico", Background = Brushes.Transparent };
        public ScrollViewer Rolagem { get; } = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        protected PaginaDeTeste()
        {
            Grafico.MouseWheel += (_, e) => e.Handled = true;
            RolagemRepassada.SetAtiva(Grafico, true);
            var pilha = new StackPanel();
            pilha.Children.Add(Cartao);
            pilha.Children.Add(Grafico);
            for (var i = 0; i < 8; i++) pilha.Children.Add(new Border { Height = 300 });
            Rolagem.Content = pilha;
            Content = Rolagem;
        }
    }

    public sealed class PaginaComoAntes : PaginaDeTeste { }

    public sealed class PaginaCorrigida : PaginaDeTeste
    {
        public PaginaCorrigida() => ScrollViewer.SetCanContentScroll(this, false);
    }

    private static (Window janela, T pagina) Hospedar<T>() where T : PaginaDeTeste
    {
        var nav = new NavigationView { PaneDisplayMode = NavigationViewPaneDisplayMode.Left, IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed };
        nav.MenuItems.Add(new NavigationViewItem { Content = "Página", TargetPageType = typeof(T) });
        var janela = new Window
        {
            Width = 800, Height = 600, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Content = nav,
        };
        janela.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary());
        janela.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
        janela.Show();
        Assert.True(nav.Navigate(typeof(T)));
        Ocioso();
        var pagina = Descendentes(nav).OfType<T>().Single();
        return (janela, pagina);
    }

    private static void Ocioso()
    {
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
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

    private static List<ScrollViewer> RolagensAcima(DependencyObject o)
    {
        var lista = new List<ScrollViewer>();
        for (var atual = VisualTreeHelper.GetParent(o); atual is not null; atual = VisualTreeHelper.GetParent(atual))
            if (atual is ScrollViewer sv) lista.Add(sv);
        return lista;
    }

    private static void GirarParaBaixo(UIElement alvo, bool comoGrafico)
    {
        // Como o InputManager: primeiro o Preview (túnel), depois o MouseWheel (bolha) se ninguém tratou.
        var preview = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
            { RoutedEvent = UIElement.PreviewMouseWheelEvent, Source = alvo };
        alvo.RaiseEvent(preview);
        if (!preview.Handled)
            alvo.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
                { RoutedEvent = UIElement.MouseWheelEvent, Source = alvo });
        Assert.Equal(comoGrafico, preview.Handled);
        Ocioso();
    }

    [Fact]
    public void Como_antes_o_presenter_embrulha_a_pagina_e_a_roda_nao_rola_nada()
    {
        EmSta(() =>
        {
            var (janela, pagina) = Hospedar<PaginaComoAntes>();
            try
            {
                var externo = RolagensAcima(pagina).OfType<DynamicScrollViewer>().Single();
                // O da página tem altura infinita: não rola. O de fora é quem tem barra.
                Assert.Equal(0, pagina.Rolagem.ScrollableHeight);
                Assert.True(externo.ScrollableHeight > 0);

                GirarParaBaixo(pagina.Cartao, comoGrafico: false);
                GirarParaBaixo(pagina.Grafico, comoGrafico: true);

                Assert.Equal(0, externo.VerticalOffset);
                Assert.Equal(0, pagina.Rolagem.VerticalOffset);
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Com_CanContentScroll_false_a_pagina_tem_um_unico_ScrollViewer_efetivo_e_a_roda_rola()
    {
        EmSta(() =>
        {
            var (janela, pagina) = Hospedar<PaginaCorrigida>();
            try
            {
                Assert.Empty(RolagensAcima(pagina));
                Assert.True(pagina.Rolagem.ScrollableHeight > 0);
                Assert.True(pagina.Rolagem.ViewportHeight < 600);

                GirarParaBaixo(pagina.Cartao, comoGrafico: false);
                var aposCartao = pagina.Rolagem.VerticalOffset;
                Assert.True(aposCartao > 0, "a roda sobre um cartão deve rolar a página");

                GirarParaBaixo(pagina.Grafico, comoGrafico: true);
                Assert.True(pagina.Rolagem.VerticalOffset > aposCartao, "a roda sobre o gráfico deve rolar a página");
            }
            finally { janela.Close(); }
        });
    }

    [Theory]
    [InlineData("InicioPage.xaml")]
    [InlineData("CategoriasPage.xaml")]
    [InlineData("ConfiguracoesPage.xaml")]
    [InlineData("LancamentosPage.xaml")]
    public void Paginas_com_rolagem_propria_desligam_o_ScrollViewer_do_NavigationView(string arquivo)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Financas.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var xaml = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Financas.App", "Views", arquivo));
        var raiz = xaml[..xaml.IndexOf('>')];
        Assert.Contains("ScrollViewer.CanContentScroll=\"False\"", raiz);
        // Toda página tem o seu próprio rolador (ScrollViewer na raiz ou a grade de Lançamentos).
        Assert.True(xaml.Contains("<ScrollViewer") || xaml.Contains("<DataGrid"));
    }
}
