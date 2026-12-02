using Financas.Mobile.ViewModels;

namespace Financas.Mobile.Views;

public partial class VincularPage : ContentPage
{
    private readonly VincularViewModel _vm;

    public VincularPage(VincularViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            await _vm.CarregarAsync(); // já não lança; o try protege o async void de qualquer mudança futura
        }
        catch (Exception ex)
        {
            Infra.Registro.Erro(ex, "VincularPage.OnAppearing");
        }
    }
}
