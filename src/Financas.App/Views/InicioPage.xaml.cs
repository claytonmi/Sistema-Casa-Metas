using System.Windows.Controls;
using Financas.App.ViewModels;

namespace Financas.App.Views;

public partial class InicioPage : Page
{
    public InicioPage(InicioViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        // Recarrega a cada vez que a página é exibida (os dados podem ter mudado em outra tela).
        Loaded += async (_, _) =>
        {
            viewModel.EsquecerUltimaBaixa();
            await viewModel.CarregarAsync();
        };
    }
}
