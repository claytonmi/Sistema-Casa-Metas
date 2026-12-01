using Financas.Application.Configuracoes;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Financas.App.Infra;

public sealed class TemaAplicador : ITemaAplicador
{
    public void Aplicar(TemaApp tema)
    {
        var aplicado = tema switch
        {
            TemaApp.Claro => ApplicationTheme.Light,
            TemaApp.Escuro => ApplicationTheme.Dark,
            _ => ApplicationThemeManager.GetSystemTheme() == SystemTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light,
        };
        ApplicationThemeManager.Apply(aplicado, WindowBackdropType.Mica, true);
    }
}
