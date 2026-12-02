using Financas.Mobile.Views;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace Financas.Mobile.Infra;

/// <summary>Troca de tela raiz, tela "Sincronizando…", leitura de QR e navegador. Tudo na thread da UI.</summary>
public interface INavegacao
{
    Task MostrarPrincipalAsync();
    Task MostrarVincularAsync();
    /// <summary>Mostra ou esconde a tela modal "Sincronizando…", que cobre as abas e bloqueia a navegação (só no botão ⟳).</summary>
    Task AtualizarSincronizandoAsync(bool mostrar);
    /// <summary>Abre a câmera e devolve o texto do primeiro QR lido, ou null se o usuário voltou.</summary>
    Task<string?> LerQrAsync();
    Task AbrirNoNavegadorAsync(Uri url);
    Task NaUiAsync(Action acao);
    /// <summary>Abre uma tela por cima da aba atual (formulário, baixa); ela se fecha com <see cref="FecharAsync"/>.</summary>
    Task AbrirAsync(Func<Page> criar);
    /// <summary>
    /// Abre uma "folha" por cima de tudo (modal de fundo escurecido; a própria página anima a subida). Fecha com
    /// <see cref="FecharAsync"/>.
    /// </summary>
    Task AbrirFolhaAsync(Func<Page> criar);
    /// <summary>Fecha a tela aberta por <see cref="AbrirAsync"/> ou <see cref="AbrirFolhaAsync"/>, se ela ainda for a do topo.</summary>
    Task FecharAsync(Page pagina);
    /// <summary>Troca para a aba Lançamentos (quem chama aplica o filtro antes).</summary>
    Task IrParaLancamentosAsync();
}

public sealed class Navegacao(IServiceProvider servicos) : INavegacao
{
    private readonly SemaphoreSlim _trava = new(1, 1);
    private SincronizandoPage? _sincronizando;
    private volatile bool _desejado;
    private readonly HashSet<Page> _folhas = [];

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

    public Task AbrirAsync(Func<Page> criar) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        if (Janela?.Page?.Navigation is not { } nav) return;
        await nav.PushAsync(criar());
    });

    public Task AbrirFolhaAsync(Func<Page> criar) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        if (Janela?.Page?.Navigation is not { } nav) return;
        var pagina = criar();
        // Antes do push: o MAUI copia o modo do teclado da Activity para a janela do modal ao criá-la.
        _folhas.Add(pagina);
        TecladoEncolheTela(true);
        try { await nav.PushModalAsync(pagina, animated: false); }
        catch
        {
            SairDaFolha(pagina);
            throw;
        }
    });

    public Task FecharAsync(Page pagina) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        // Só tira a página se ela ainda for a do topo da pilha (o Voltar pode já tê-la fechado).
        if (pagina.Navigation.ModalStack.LastOrDefault() == pagina) await pagina.Navigation.PopModalAsync(animated: false);
        else if (pagina.Navigation.NavigationStack.LastOrDefault() == pagina) await pagina.Navigation.PopAsync();
        if (!pagina.Navigation.ModalStack.Contains(pagina)) SairDaFolha(pagina);
    });

    /// <summary>
    /// Teclado nas folhas (MAUI 10.0.110): o padrão do app é Pan (default de
    /// <c>Application.WindowSoftInputModeAdjust</c>), e com Pan o SafeAreaEdges do MAUI consome os recuos e ignora o
    /// teclado (SafeAreaExtensions: AdjustPan → WindowInsetsCompat.Consumed). Por isso o modo vira Resize só enquanto
    /// uma folha está aberta e volta a Pan ao fechar; o resto do app não muda. Não há folga dupla: abaixo do API 30 a
    /// janela do modal não é edge-to-edge, o sistema a encolhe e consome o recuo do teclado (o SafeArea recebe 0);
    /// do API 30 em diante o modal é edge-to-edge, o sistema não encolhe e o SafeAreaEdges="All" da folha aplica o
    /// recuo (e zera o que a própria margem já cobre).
    /// </summary>
    private static void TecladoEncolheTela(bool encolhe) =>
        Microsoft.Maui.Controls.Application.Current?
            .On<Microsoft.Maui.Controls.PlatformConfiguration.Android>()
            .UseWindowSoftInputModeAdjust(encolhe ? WindowSoftInputModeAdjust.Resize : WindowSoftInputModeAdjust.Pan);

    private void SairDaFolha(Page pagina)
    {
        if (_folhas.Remove(pagina) && _folhas.Count == 0) TecladoEncolheTela(false);
    }

    public Task IrParaLancamentosAsync() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        if (Janela?.Page is AppShell shell) await shell.GoToAsync("//lancamentos");
    });

    /// <summary>Tira a tela "Sincronizando…" da raiz antiga, troca a raiz e a repõe se ainda estiver sincronizando.</summary>
    private Task TrocarRaizAsync(Func<Page> criar) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        await _trava.WaitAsync();
        try
        {
            await EsconderAsync();
            // A raiz nova descarta os modais da antiga, folhas incluídas.
            foreach (var folha in _folhas.ToList()) SairDaFolha(folha);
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
