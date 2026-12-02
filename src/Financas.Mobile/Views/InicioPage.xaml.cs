using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels;

namespace Financas.Mobile.Views;

public partial class InicioPage : ContentPage
{
    private readonly InicioViewModel? _vm;

    public InicioPage()
    {
        InitializeComponent();
        // Única instância (como Lançamentos): sobrevive à troca de raiz e recebe o aviso de sincronização.
        BindingContext = _vm = IPlatformApplication.Current?.Services.GetService<InicioViewModel>();
    }

    /// <summary>Recarrega ao entrar na aba e ao voltar de Lançamentos ou de Personalizar.</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            if (_vm is not null) await _vm.CarregarAsync(); // já não lança; o try protege o async void
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "InicioPage.OnAppearing");
        }
    }
}
