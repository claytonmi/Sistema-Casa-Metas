using System.Windows.Controls;
using Financas.App.ViewModels;

namespace Financas.App.Views;

public partial class ConfiguracoesPage : Page
{
    public ConfiguracoesPage(ConfiguracoesViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        Loaded += async (_, _) => await viewModel.CarregarAsync();
    }
}
