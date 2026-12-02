namespace Financas.Application.Sincronizacao.Celular;

/// <summary>Quem pediu a sincronização (spec §14).</summary>
public enum OrigemSincronizacao
{
    /// <summary>Botão ⟳: a pessoa espera o resultado, a tela "Sincronizando…" bloqueia as abas.</summary>
    Manual,
    /// <summary>Ao abrir ou voltar ao app: roda sem bloquear, só a barra de status mostra "Sincronizando…".</summary>
    Automatica,
    /// <summary>WorkManager, a cada ~15 min no Wi-Fi, com ou sem o app aberto.</summary>
    SegundoPlano
}

/// <summary>Decisões da sincronização sem a pessoa pedir (spec §14), fora da UI para serem testadas.</summary>
public static class PoliticaSincronizacao
{
    /// <summary>A tela modal "Sincronizando…" aparece só quando a pessoa toca em ⟳.</summary>
    public static bool BloqueiaTela(OrigemSincronizacao origem) => origem == OrigemSincronizacao.Manual;

    /// <summary>O trabalho periódico é agendado para celulares vinculados e não desvinculados pelo PC.</summary>
    public static bool DeveAgendar(EstadoSincronizacao estado)
    {
        ArgumentNullException.ThrowIfNull(estado);
        return estado.Vinculado && !estado.Revogado;
    }

    /// <summary>
    /// O trabalho periódico só tenta a rede com vínculo ativo e Wi-Fi; nos demais casos termina sem fazer nada
    /// (sem vínculo, desvinculado ou fora de casa, a sincronização daria só a mesma mensagem de falha).
    /// </summary>
    public static bool DeveSincronizarEmSegundoPlano(EstadoSincronizacao estado, bool temRedeLocal) =>
        DeveAgendar(estado) && temRedeLocal;

    /// <summary>
    /// Depois de uma sincronização em segundo plano, a barra e as listas só são atualizadas se ela deu certo: uma falha
    /// (PC desligado, por exemplo) não troca o que a pessoa está vendo por uma mensagem de erro que ela não pediu.
    /// </summary>
    public static bool AtualizaTelas(ResultadoCelular? resultado) => resultado?.Sync.Sucesso == true;
}

/// <summary>
/// Último resultado registrado na barra. Quem se junta a uma sincronização em andamento (o WorkManager durante a do
/// app, por exemplo) recebe a mesma instância: <see cref="Registrar"/> devolve false para ela, e as telas não recarregam
/// duas vezes pela mesma sincronização. Seguro entre threads.
/// </summary>
public sealed class UltimoResultado
{
    private ResultadoCelular? _valor;

    public ResultadoCelular? Valor => Volatile.Read(ref _valor);

    /// <summary>Guarda <paramref name="resultado"/>; false se ele já era o último registrado (mesma sincronização).</summary>
    public bool Registrar(ResultadoCelular resultado)
    {
        ArgumentNullException.ThrowIfNull(resultado);
        return !ReferenceEquals(Interlocked.Exchange(ref _valor, resultado), resultado);
    }
}

/// <summary>
/// Executa uma ação assíncrona uma vez por processo, fora da thread de quem chama: chamadas simultâneas (o app abrindo
/// e o WorkManager) esperam a mesma execução; depois de um sucesso, as próximas voltam na hora; depois de uma falha, a
/// próxima chamada tenta de novo.
/// </summary>
public sealed class ExecucaoUnica(Func<Task> acao)
{
    private readonly object _trava = new();
    private Task? _tarefa;

    public Task GarantirAsync()
    {
        lock (_trava)
        {
            if (_tarefa is null || _tarefa.IsFaulted || _tarefa.IsCanceled) _tarefa = Task.Run(acao);
            return _tarefa;
        }
    }
}
