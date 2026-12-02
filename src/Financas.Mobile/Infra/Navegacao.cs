using Financas.Mobile.Views;

namespace Financas.Mobile.Infra;

/// <summary>Troca de tela raiz, tela "Sincronizando…", leitura de QR e navegador. Tudo na thread da UI.</summary>
public interface INavegacao
{
    Task MostrarPrincipalAsync();
    Task MostrarVincularAsync();
    /// <summary>Mostra ou esconde a tela modal "Sincronizando…", que cobre as abas e bloqueia a navegação.</summary>
    Task AtualizarSincronizandoAsync(bool mostrar);
    /// <summary>Abre a câmera e devolve o texto do primeiro QR lido, ou null se o usuário voltou.</summary>
    Task<string?> LerQrAsync();
    Task AbrirNoNavegadorAsync(Uri url);
    Task NaUiAsync(Action acao);
}

public sealed class Navegacao(IServiceProvider servicos) : INavegacao
{
    private readonly SemaphoreSlim _trava = new(1, 1);
    private SincronizandoPage? _sincronizando;
    private volatile bool _desejado;

    public Window? Janela { get; set; }

    public bool NaPrincipal => Janela?.Page is AppShell;

    public Task MostrarPrincipalAsync() => TrocarRaizAsync(() => servicos.GetRequiredService<AppShell>());

    public Task MostrarVincularAsync() => TrocarRaizAsync(() => servicos.GetRequiredService<VincularPage>());

    /// <summary>
    /// Guarda o pedido na hora (os avisos de início/fim chegam em ordem) e aplica o último na thread da UI: assim um
    /// "esconder" que chega antes do "mostrar" terminar não deixa a tela presa.
    /// </summary>
    public Task AtualizarSincronizandoAsync(bool mostrar)
    {
        _desejado = mostrar;
        return MainThread.InvokeOnMainThreadAsync(async () =>
        {
            await _trava.WaitAsync();
            try { await AplicarAsync(); }
            finally { _trava.Release(); }
        });
    }

    public async Task<string?> LerQrAsync()
    {
        var pagina = new LerQrPage();
        await MainThread.InvokeOnMainThreadAsync(() => Janela!.Page!.Navigation.PushModalAsync(pagina));
        return await pagina.Resultado;
    }

    public Task AbrirNoNavegadorAsync(Uri url) => MainThread.InvokeOnMainThreadAsync(() => Launcher.Default.OpenAsync(url));

    public Task NaUiAsync(Action acao) => MainThread.InvokeOnMainThreadAsync(acao);

    /// <summary>Tira a tela "Sincronizando…" da raiz antiga, troca a raiz e a repõe se ainda estiver sincronizando.</summary>
    private Task TrocarRaizAsync(Func<Page> criar) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        await _trava.WaitAsync();
        try
        {
            await EsconderAsync();
            Janela!.Page = criar();
            await AplicarAsync();
        }
        finally
        {
            _trava.Release();
        }
    });

    private async Task AplicarAsync()
    {
        if (_desejado && _sincronizando is null && Janela?.Page?.Navigation is { } nav)
        {
            _sincronizando = new SincronizandoPage();
            await nav.PushModalAsync(_sincronizando, animated: false);
        }
        if (!_desejado) await EsconderAsync();
    }

    private async Task EsconderAsync()
    {
        if (_sincronizando is not { } pagina) return;
        _sincronizando = null;
        if (pagina.Navigation.ModalStack.Contains(pagina)) await pagina.Navigation.PopModalAsync(animated: false);
    }
}
