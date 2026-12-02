using Financas.Mobile.ViewModels;

namespace Financas.Mobile.Views;

/// <summary>Barra de status para o topo de cada aba; todas compartilham o mesmo <see cref="SincronizacaoViewModel"/>.</summary>
public partial class BarraStatusView : ContentView
{
    public BarraStatusView()
    {
        InitializeComponent();
        BindingContext = IPlatformApplication.Current?.Services.GetService<SincronizacaoViewModel>();
    }
}
