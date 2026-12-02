using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels;

namespace Financas.Mobile.Views;

/// <summary>Novo lançamento / editar. Fecha ao salvar ou cancelar (o Voltar do Android também fecha, sem salvar).</summary>
public partial class LancamentoFormularioPage : ContentPage
{
    public LancamentoFormularioPage(LancamentoFormularioViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
        vm.Concluido += async (_, _) =>
        {
            try { await Fechar.FecharAsync(this); }
            catch (Exception ex) { Registro.Erro(ex, "Formulario.Fechar"); }
        };
    }
}

/// <summary>Tira a página do topo da pilha da aba, se ela ainda estiver lá.</summary>
internal static class Fechar
{
    public static async Task FecharAsync(Page pagina)
    {
        if (IPlatformApplication.Current?.Services.GetService<INavegacao>() is { } nav) await nav.FecharAsync(pagina);
    }
}
