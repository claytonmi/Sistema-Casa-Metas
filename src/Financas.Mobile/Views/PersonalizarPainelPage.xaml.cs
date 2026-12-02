using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels;

namespace Financas.Mobile.Views;

/// <summary>Personalizar painel (visível e ordem, só neste aparelho). Fecha ao salvar, restaurar ou cancelar.</summary>
public partial class PersonalizarPainelPage : ContentPage
{
    public PersonalizarPainelPage(PersonalizarPainelViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
        vm.Concluido += async (_, _) =>
        {
            try { await Fechar.FecharAsync(this); }
            catch (Exception ex) { Registro.Erro(ex, "Personalizar.Fechar"); }
        };
    }

    /// <summary>Tocar no nome também marca/desmarca (a caixinha sozinha é um alvo pequeno).</summary>
    private void AoTocarTitulo(object? sender, TappedEventArgs e)
    {
        try
        {
            if ((sender as BindableObject)?.BindingContext is ItemPersonalizar item) item.Visivel = !item.Visivel;
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Personalizar.Tocar");
        }
    }
}
