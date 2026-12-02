using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels;

namespace Financas.Mobile.Views;

/// <summary>Dar baixa (data e valor pago). Fecha ao confirmar ou cancelar.</summary>
public partial class DarBaixaPage : ContentPage
{
    public DarBaixaPage(DarBaixaViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
        vm.Concluido += async (_, _) =>
        {
            try { await Fechar.FecharAsync(this); }
            catch (Exception ex) { Registro.Erro(ex, "DarBaixa.Fechar"); }
        };
    }
}
