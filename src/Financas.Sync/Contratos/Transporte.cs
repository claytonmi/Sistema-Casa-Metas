namespace Financas.Sync.Contratos;

public interface ITransporteSincronizacao
{
    Task<RespostaSync> SincronizarAsync(PedidoSync p, CancellationToken ct);
}

public class ErroSyncException(ErroSync erro) : Exception(erro.Mensagem)
{
    public ErroSync Erro { get; } = erro;
}

public class PcNaoEncontradoException(string mensagem, Exception? inner = null) : Exception(mensagem, inner);
