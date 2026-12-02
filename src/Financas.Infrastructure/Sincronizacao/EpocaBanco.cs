using Financas.Application.Abstracoes;
using Financas.Application.Sincronizacao;

namespace Financas.Infrastructure.Sincronizacao;

/// <summary>
/// Época do banco do PC (spec §8.3): um Guid gravado no banco e num arquivo ao lado dele (<c>{banco}.epoca</c>).
/// Se o arquivo faltar (banco levado para outro PC) ou as duas cópias divergirem (backup restaurado por cima),
/// nasce uma nova época, e os celulares reenviam tudo o que têm.
/// </summary>
public static class EpocaBanco
{
    public const string Chave = ServicoSincronizacaoPc.ChaveEpoca;

    public static string CaminhoArquivo(string caminhoBanco) => caminhoBanco + ".epoca";

    /// <summary>
    /// Devolve a época válida, gerando uma nova se preciso. Grava o arquivo na hora; a gravação no banco fica
    /// pendente no <paramref name="configuracoes"/> e é confirmada por quem chama (se falhar, as cópias divergem
    /// e a próxima abertura gera outra época — o lado seguro).
    /// </summary>
    public static async Task<Guid> GarantirAsync(string caminhoBanco, IConfiguracaoRepository configuracoes)
    {
        var arquivo = CaminhoArquivo(caminhoBanco);
        var noBanco = Guid.TryParse(await configuracoes.ObterAsync(Chave), out var b) ? b : (Guid?)null;
        var noArquivo = File.Exists(arquivo) && Guid.TryParse((await File.ReadAllTextAsync(arquivo)).Trim(), out var a)
            ? a : (Guid?)null;
        if (noBanco is { } atual && atual != Guid.Empty && noArquivo == atual) return atual;

        var nova = Guid.NewGuid();
        await configuracoes.DefinirAsync(Chave, nova.ToString());
        await File.WriteAllTextAsync(arquivo, nova.ToString());
        return nova;
    }
}
