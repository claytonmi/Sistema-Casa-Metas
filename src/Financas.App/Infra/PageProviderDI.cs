using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Abstractions;

namespace Financas.App.Infra;

public sealed class PageProviderDI(IServiceProvider servicos) : INavigationViewPageProvider
{
    public object? GetPage(Type pageType) => servicos.GetRequiredService(pageType);
}
