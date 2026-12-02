using System.Windows;
using System.Windows.Threading;
using Wpf.Ui.Appearance;

namespace Financas.App.Tests;

/// <summary>Todos os testes que criam elementos WPF: rodam em série, nunca em paralelo.</summary>
[CollectionDefinition(Nome, DisableParallelization = true)]
public sealed class ColecaoWpf
{
    public const string Nome = "WPF";
}

/// <summary>
/// Uma única thread STA, dona da única <see cref="Application"/> do processo, onde rodam todos os testes de tela.
/// A página de Lançamentos precisa da Application (resolve estilos do WPF-UI com StaticResource ao ser criada, antes
/// de ter janela); com tudo na mesma thread nada do WPF/WPF-UI cruza threads. Os recursos do WPF-UI só ficam na
/// Application durante os testes que pedem (<c>recursosWpfUi</c>), para os demais medirem como se ela não existisse.
/// </summary>
public static class TelaWpf
{
    private static readonly Lazy<Dispatcher> Thread = new(() =>
    {
        Dispatcher? dispatcher = null;
        using var pronto = new ManualResetEventSlim();
        var t = new System.Threading.Thread(() =>
        {
            _ = System.Windows.Application.Current ?? new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            dispatcher = Dispatcher.CurrentDispatcher;
            pronto.Set();
            Dispatcher.Run();
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        pronto.Wait();
        return dispatcher!;
    });

    public static void EmSta(Action acao, bool recursosWpfUi = false, ApplicationTheme tema = ApplicationTheme.Light) =>
        EmSta(() => { acao(); return Task.CompletedTask; }, recursosWpfUi, tema);

    /// <param name="tema">Tema dos recursos do WPF-UI (claro ou escuro), como o que as Configurações aplicam.</param>
    public static void EmSta(Func<Task> acao, bool recursosWpfUi = false, ApplicationTheme tema = ApplicationTheme.Light)
    {
        var tarefa = Thread.Value.InvokeAsync(async () =>
        {
            var recursos = System.Windows.Application.Current.Resources.MergedDictionaries;
            Assert.Empty(recursos);
            if (recursosWpfUi)
            {
                recursos.Add(new Wpf.Ui.Markup.ThemesDictionary { Theme = tema });
                recursos.Add(new Wpf.Ui.Markup.ControlsDictionary());
                LigarUiApplication();
            }
            try { await acao(); }
            finally
            {
                foreach (Window w in System.Windows.Application.Current.Windows) w.Close();
                recursos.Clear();
            }
        }).Task.Unwrap();
        if (Task.WhenAny(tarefa, Task.Delay(TimeSpan.FromSeconds(60))).GetAwaiter().GetResult() != tarefa)
            throw new TimeoutException("a tela não respondeu");
        tarefa.GetAwaiter().GetResult();
    }

    /// <summary>
    /// O WPF-UI guarda numa estática (UiApplication.Current) a Application do primeiro uso, mas só se ela já tinha os
    /// recursos do WPF-UI; senão passa a usar um dicionário próprio para sempre e o ApplicationThemeManager troca o
    /// tema nele, não na Application. Aqui os recursos entram e saem a cada teste: refaz o vínculo para que a troca de
    /// tema em tela (como nas Configurações) aja sobre os recursos que a tela usa.
    /// Depende de um detalhe interno do WPF-UI 4.3.0 (o único campo estático privado do tipo UiApplication): ao atualizar
    /// o pacote, conferir; o Single() e o Assert abaixo falham de forma clara se ele mudar.
    /// </summary>
    private static void LigarUiApplication()
    {
        var campo = typeof(Wpf.Ui.UiApplication)
            .GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Single(f => f.FieldType == typeof(Wpf.Ui.UiApplication));
        campo.SetValue(null, null);
        Assert.Same(System.Windows.Application.Current.Resources, Wpf.Ui.UiApplication.Current.Resources);
    }
}
