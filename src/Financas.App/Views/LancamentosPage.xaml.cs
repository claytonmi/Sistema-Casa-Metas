using System.Windows.Controls;
using Financas.App.ViewModels;

namespace Financas.App.Views;

public partial class LancamentosPage : Page
{
    public LancamentosPage(LancamentosViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
