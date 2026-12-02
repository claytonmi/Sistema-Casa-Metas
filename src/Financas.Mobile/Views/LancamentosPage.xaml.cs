using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels;

namespace Financas.Mobile.Views;

public partial class LancamentosPage : ContentPage
{
    private readonly LancamentosViewModel? _vm;

    public LancamentosPage()
    {
        InitializeComponent();
        // Única instância (como a barra de status): sobrevive à troca de raiz e recebe o aviso de sincronização.
        BindingContext = _vm = IPlatformApplication.Current?.Services.GetService<LancamentosViewModel>();
    }

    /// <summary>Recarrega ao entrar na aba e ao voltar do formulário ou da baixa.</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            if (_vm is not null) await _vm.CarregarAsync(); // já não lança; o try protege o async void
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "LancamentosPage.OnAppearing");
        }
    }
}
