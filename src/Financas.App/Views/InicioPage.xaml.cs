using System.Windows.Controls;
using Financas.App.ViewModels;

namespace Financas.App.Views;

public partial class InicioPage : Page
{
    public InicioPage(InicioViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
