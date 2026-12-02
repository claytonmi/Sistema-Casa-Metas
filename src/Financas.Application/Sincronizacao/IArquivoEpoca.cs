namespace Financas.Application.Sincronizacao;

/// <summary>
/// Arquivo ao lado do banco do PC com a época e o maior cursor já entregue a um celular. Fica fora do banco
/// para sobreviver a um backup restaurado por cima: se o banco voltar para trás, a divergência aparece.
/// </summary>
public interface IArquivoEpoca
{
    /// <summary>Conteúdo atual; (null, 0) se o arquivo não existir ou for ilegível. Arquivo de uma linha: cursor 0.</summary>
    (Guid? Epoca, long CursorMaximo) Ler();

    void Gravar(Guid epoca, long cursorMaximo);
}
