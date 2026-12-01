using System.Windows.Controls;
using Financas.App.ViewModels;

namespace Financas.App.Views;

public partial class CategoriasPage : Page
{
    public CategoriasPage(CategoriasViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
