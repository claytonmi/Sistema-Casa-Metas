using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Financas.App.Infra;

/// <summary>
/// Uma cópia do sistema por sessão do Windows e por banco. A segunda execução só pede à primeira que mostre a
/// janela (EventWaitHandle nomeado) e encerra, antes de abrir o banco ou ligar portas.
/// O hash do caminho do banco entra no nome para que um banco de teste (FINANCAS_DB) rode à parte do instalado.
/// </summary>
public sealed class InstanciaUnica : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _pedidoMostrar;
    private RegisteredWaitHandle? _espera;

    private InstanciaUnica(Mutex mutex, EventWaitHandle pedidoMostrar)
    {
        _mutex = mutex;
        _pedidoMostrar = pedidoMostrar;
    }

    /// <summary>Prefixo "Local\": vale só para a sessão do usuário atual.</summary>
    public static (string Mutex, string Evento) Nomes(string caminhoBanco)
    {
        var normalizado = Path.GetFullPath(caminhoBanco).ToUpperInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizado)))[..16];
        return ($@"Local\SistemaCasaMetas-{hash}", $@"Local\SistemaCasaMetas-{hash}-mostrar");
    }

    /// <summary>
    /// Retorna a instância (esta é a primeira cópia) ou null depois de sinalizar a cópia que já está rodando.
    /// </summary>
    public static InstanciaUnica? Obter(string caminhoBanco)
    {
        var (nomeMutex, nomeEvento) = Nomes(caminhoBanco);
        var evento = new EventWaitHandle(false, EventResetMode.AutoReset, nomeEvento);
        var mutex = new Mutex(true, nomeMutex, out var primeira);
        if (primeira) return new InstanciaUnica(mutex, evento);

        mutex.Dispose();
        try
        {
            // Deixa a primeira cópia trazer a janela para a frente (esta foi aberta pelo usuário e pode conceder isso).
            AllowSetForegroundWindow(AsfwAny);
            evento.Set();
        }
        finally
        {
            evento.Dispose();
        }
        return null;
    }

    /// <summary>Chama <paramref name="aoPedirMostrar"/> (numa thread do pool) a cada nova execução do programa.</summary>
    public void OuvirPedidos(Action aoPedirMostrar)
    {
        _espera ??= ThreadPool.RegisterWaitForSingleObject(_pedidoMostrar, (_, _) => aoPedirMostrar(), null, Timeout.Infinite,
            executeOnlyOnce: false);
    }

    public void Dispose()
    {
        _espera?.Unregister(null);
        _pedidoMostrar.Dispose();
        try { _mutex.ReleaseMutex(); }
        catch (ApplicationException) { /* liberado em outra thread: o Dispose basta */ }
        _mutex.Dispose();
    }

    private const int AsfwAny = -1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
