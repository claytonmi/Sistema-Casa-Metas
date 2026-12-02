using Financas.App.Infra;
using Financas.App.ViewModels;
using Financas.App.Views;
using Wpf.Ui;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Controls;

namespace Financas.App;

public partial class MainWindow : FluentWindow
{
    public MainWindow(INavigationViewPageProvider provedorPaginas, IContentDialogService dialogos, NavegacaoShell navegacao,
        UsuarioSeletorViewModel seletor)
    {
        DataContext = seletor;
        InitializeComponent();
        navegacao.Definir(Navegacao);
        Navegacao.SetPageProviderService(provedorPaginas);
        dialogos.SetDialogHost(HostDialogos);
        Loaded += (_, _) => Navegacao.Navigate(typeof(InicioPage));
    }
}
