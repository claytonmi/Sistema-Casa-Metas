using Financas.Application.Usuarios;
using Financas.Sync.Contratos;

namespace Financas.Application.Sincronizacao.Celular;

/// <summary>Chave do dispositivo no armazenamento seguro do aparelho (nunca no banco).</summary>
public interface ICofreChaves
{
    Task<byte[]?> LerAsync();
    Task GravarAsync(byte[] chave);
}

/// <summary>Rede do celular: descoberta do PC, transporte de sincronização e vínculo.</summary>
public interface IRedeCelular
{
    /// <summary>Endereço base do PC da família, ou null se ninguém respondeu em <paramref name="espera"/>.</summary>
    Task<Uri?> ProcurarPcAsync(Guid familiaId, TimeSpan espera, CancellationToken ct);

    ITransporteSincronizacao CriarTransporte(Uri pc, Guid dispositivoId, byte[] chave);

    /// <summary>Lança <see cref="ErroSyncException"/> ou <see cref="PcNaoEncontradoException"/>.</summary>
    Task<RespostaVinculo> VincularAsync(Convite convite, string nomeAparelho, CancellationToken ct);
}

/// <summary>Define o dispositivo que carimba as alterações locais (AlteradoPorDispositivo).</summary>
public interface IDispositivoLocal
{
    void Definir(Guid? dispositivoId);
}

/// <summary>
/// No celular, quem lança é sempre o usuário a que ele foi vinculado (não há seletor de usuário). É definido ao
/// abrir o app e a cada vínculo — inclusive depois de apagar os dados para passar a outra família.
/// </summary>
public sealed class UsuarioVinculado : IUsuarioAtual
{
    private Guid? _id;

    public Guid UsuarioId => _id ?? throw new InvalidOperationException("O celular ainda não está vinculado a um usuário.");

    public bool Definido => _id is not null;

    public void Definir(Guid? id) => _id = id;
}

/// <summary>Estado da rede do aparelho: sem Wi-Fi (nem cabo), o PC de casa não pode estar ao alcance.</summary>
public interface IConectividade
{
    /// <summary>Há uma rede local (Wi-Fi ou Ethernet) ativa.</summary>
    bool TemRedeLocal { get; }
}
