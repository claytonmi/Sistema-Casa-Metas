using System.Globalization;
using Financas.Application.Abstracoes;
using Financas.Application.Sincronizacao;

namespace Financas.Infrastructure.Sincronizacao;

/// <summary>
/// Arquivo <c>{banco}.epoca</c>: linha 1 a época, linha 2 o maior cursor já entregue a um celular
/// (arquivo antigo de uma linha vale como cursor 0). Gravação atômica (arquivo temporário + troca).
/// </summary>
public sealed class ArquivoEpoca(string caminhoBanco) : IArquivoEpoca
{
    public string Caminho { get; } = caminhoBanco + ".epoca";

    public (Guid? Epoca, long CursorMaximo) Ler()
    {
        string[] linhas;
        try
        {
            if (!File.Exists(Caminho)) return (null, 0);
            linhas = File.ReadAllLines(Caminho);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (null, 0); }

        if (linhas.Length == 0 || !Guid.TryParse(linhas[0].Trim(), out var epoca)) return (null, 0);
        var cursor = linhas.Length > 1 && long.TryParse(linhas[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var c)
            ? c : 0;
        return (epoca, cursor);
    }

    public void Gravar(Guid epoca, long cursorMaximo)
    {
        var temporario = Caminho + ".tmp";
        File.WriteAllText(temporario, epoca.ToString() + "\n" + cursorMaximo.ToString(CultureInfo.InvariantCulture) + "\n");
        File.Move(temporario, Caminho, overwrite: true);
    }
}

/// <summary>
/// Época do banco do PC (spec §8.3): um Guid gravado no banco (<c>Banco.Epoca</c>) e no <see cref="ArquivoEpoca"/>.
/// Nasce uma nova época quando o arquivo falta (banco levado para outro PC), quando as épocas divergem, ou quando
/// o banco tem <c>Sync.UltimaVersao</c> menor que o maior cursor já entregue (backup restaurado por cima, mesmo da
/// mesma época). Os celulares então reenviam tudo o que têm.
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
        var arquivo = new ArquivoEpoca(caminhoBanco);
        var noBanco = Guid.TryParse(await configuracoes.ObterAsync(Chave), out var b) ? b : (Guid?)null;
        var ultima = await UltimaVersaoAsync(configuracoes);
        var (noArquivo, cursorMaximo) = arquivo.Ler();
        if (noBanco is { } atual && atual != Guid.Empty && noArquivo == atual && ultima >= cursorMaximo) return atual;

        var nova = Guid.NewGuid();
        await configuracoes.DefinirAsync(Chave, nova.ToString());
        arquivo.Gravar(nova, ultima);
        return nova;
    }

    private static async Task<long> UltimaVersaoAsync(IConfiguracaoRepository configuracoes)
    {
        var valor = await configuracoes.ObterSemRastrearAsync(ServicoSincronizacaoPc.ChaveUltimaVersao);
        return long.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }
}
