using System.Globalization;
using Financas.Application.Abstracoes;
using Financas.Application.Usuarios;

namespace Financas.Application.Sincronizacao;

/// <summary>
/// Estado de sincronização do celular, guardado em <c>Configuracao</c> (local, não sincroniza). A chave do
/// dispositivo não fica aqui: ela vai para o armazenamento seguro do Android.
/// </summary>
public sealed record EstadoSincronizacao(
    Guid? DispositivoId, Guid? FamiliaId, string? NomeFamilia, Guid? UsuarioId, string? Endereco,
    Guid? Epoca, long Cursor, DateTime? Ultima, bool Revogado)
{
    public const string ChaveCursor = "Sync.Cursor";
    public const string ChaveEpoca = "Sync.Epoca";
    public const string ChaveUltima = "Sync.Ultima";
    public const string ChaveEndereco = "Sync.Endereco";
    public const string ChaveDispositivo = "Dispositivo.Id";
    public const string ChaveFamiliaId = FamiliaService.ChaveId;
    public const string ChaveFamiliaNome = FamiliaService.ChaveNome;
    public const string ChaveUsuario = "Usuario.Id";
    public const string ChaveRevogado = "Sync.Revogado";

    /// <summary>Vinculado a uma família (mesmo que desvinculado depois pelo PC).</summary>
    public bool Vinculado => DispositivoId is not null && FamiliaId is not null;

    public static async Task<EstadoSincronizacao> LerAsync(IConfiguracaoRepository c)
    {
        var ultima = DateTime.TryParse(await c.ObterAsync(ChaveUltima), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var u) ? u : (DateTime?)null;
        return new EstadoSincronizacao(
            LerGuid(await c.ObterAsync(ChaveDispositivo)),
            LerGuid(await c.ObterAsync(ChaveFamiliaId)),
            await c.ObterAsync(ChaveFamiliaNome),
            LerGuid(await c.ObterAsync(ChaveUsuario)),
            Vazio(await c.ObterAsync(ChaveEndereco)),
            LerGuid(await c.ObterAsync(ChaveEpoca)),
            long.TryParse(await c.ObterAsync(ChaveCursor), NumberStyles.Integer, CultureInfo.InvariantCulture, out var cursor) ? cursor : 0,
            ultima,
            await c.ObterAsync(ChaveRevogado) == "true");
    }

    internal static string Texto(long v) => v.ToString(CultureInfo.InvariantCulture);
    internal static string Texto(DateTime utc) => ConversorRegistros.ParaUtc(utc).ToString("O", CultureInfo.InvariantCulture);

    private static Guid? LerGuid(string? s) => Guid.TryParse(s, out var g) && g != Guid.Empty ? g : null;
    private static string? Vazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
