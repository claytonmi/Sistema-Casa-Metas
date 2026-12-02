using System.Text.Json;
using Financas.Domain;

namespace Financas.Sync.Contratos;

/// <summary>Tipo: "Lancamento" | "Recorrencia" | "Categoria" | "Usuario". Dados traz os campos próprios da entidade (sem GeradoAte, sem PendenteEnvio).</summary>
public record RegistroDto(
    string Tipo, Guid Id, long Versao, DateTime AlteradoEm, Guid? AlteradoPorDispositivo,
    bool Excluido, bool Gerado, IntencaoAlteracao Intencao, JsonElement Dados);

public record PedidoSync(
    int VersaoProtocolo, Guid DispositivoId, Guid Epoca, long Cursor,
    DateTime AgoraCelularUtc, IReadOnlyList<RegistroDto> Alteracoes, Guid Nonce = default);

public record RespostaSync(
    Guid Epoca, long NovoCursor, DateTime AgoraPcUtc, IReadOnlyList<RegistroDto> Registros,
    int? VersaoAppDisponivel, string? TokenDownloadApp);

public record PedidoVinculo(Guid FamiliaId, Guid UsuarioId, string NomeAparelho);

public record RespostaVinculo(Guid DispositivoId, byte[] ChaveDispositivo, string NomeFamilia, string NomeUsuario);

/// <summary>Codigo: "protocolo" | "revogado" | "familia" | "invalido" | "servidor" (erro inesperado no PC) | "pedido" (400: pedido mal formado).</summary>
public record ErroSync(string Codigo, string Mensagem);
