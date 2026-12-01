using System.Windows;
using Financas.Application.Configuracoes;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Financas.App.Infra;

public sealed class TemaAplicador : ITemaAplicador
{
    private Window? _janela;
    private TemaApp _tema = TemaApp.Sistema;
    private bool _observando;

    public void Aplicar(TemaApp tema)
    {
        _tema = tema;
        var aplicado = tema switch
        {
            TemaApp.Claro => ApplicationTheme.Light,
            TemaApp.Escuro => ApplicationTheme.Dark,
            _ => ApplicationThemeManager.GetSystemTheme() == SystemTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light,
        };
        ApplicationThemeManager.Apply(aplicado, WindowBackdropType.Mica, true);
        AtualizarObservacao();
    }

    public void Definir(Window janela)
    {
        _janela = janela;
        AtualizarObservacao();
    }

    private void AtualizarObservacao()
    {
        if (_janela is null) return;
        if (_tema == TemaApp.Sistema)
        {
            if (_observando) return;
            SystemThemeWatcher.Watch(_janela, WindowBackdropType.Mica, true);
            _observando = true;
        }
        else if (_observando)
        {
            SystemThemeWatcher.UnWatch(_janela);
            _observando = false;
        }
    }
}
