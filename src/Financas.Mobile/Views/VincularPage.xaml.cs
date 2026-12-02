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
        await _vm.CarregarAsync();
    }
}
