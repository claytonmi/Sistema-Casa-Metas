using System.IO;

namespace Financas.App.Infra;

/// <summary>
/// Registro de erros em arquivo: <c>&lt;pasta do banco&gt;\logs\erro-yyyyMMdd.txt</c>.
/// Nunca lança exceção: um log que falha não pode derrubar o tratamento de outro erro.
/// </summary>
public static class RegistroErros
{
    private static readonly object Trava = new();

    public static void Gravar(Exception? ex)
    {
        if (ex is null) return;
        try
        {
            var pastaBanco = Path.GetDirectoryName(Path.GetFullPath(App.CaminhoPadraoBanco()));
            if (string.IsNullOrEmpty(pastaBanco)) return;
            var pasta = Path.Combine(pastaBanco, "logs");
            Directory.CreateDirectory(pasta);
            var arquivo = Path.Combine(pasta, $"erro-{DateTime.Now:yyyyMMdd}.txt");
            var texto = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}";
            lock (Trava) File.AppendAllText(arquivo, texto);
        }
        catch
        {
            // ignorado de propósito
        }
    }
}
