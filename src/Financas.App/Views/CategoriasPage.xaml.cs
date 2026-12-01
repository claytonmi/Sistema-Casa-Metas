using System.Windows.Controls;
using Financas.App.ViewModels;

namespace Financas.App.Views;

public partial class CategoriasPage : Page
{
    public CategoriasPage(CategoriasViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        // Recarrega a cada vez que a página é exibida.
        Loaded += async (_, _) => await viewModel.CarregarAsync();
    }
}
