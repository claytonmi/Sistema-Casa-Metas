using Financas.App.Views;
using Wpf.Ui.Controls;

namespace Financas.App.Infra;

/// <summary>Implementação sobre o NavigationView da janela principal (registrado por <see cref="Definir"/>).</summary>
public sealed class NavegacaoShell : INavegacao
{
    private NavigationView? _view;

    public void Definir(NavigationView view) => _view = view;

    public void IrParaLancamentos() => _view?.Navigate(typeof(LancamentosPage));
}
