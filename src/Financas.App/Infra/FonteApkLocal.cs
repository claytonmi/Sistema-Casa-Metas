using System.Globalization;
using System.IO;
using Financas.Sync.Servidor;

namespace Financas.App.Infra;

/// <summary>
/// APK incluído na instalação: <c>{pasta do exe}\app\CasaMetas.apk</c>, com o versionCode em <c>versao.txt</c>
/// na mesma pasta. Lido a cada consulta (o arquivo pode ser trocado por uma atualização sem reiniciar).
/// </summary>
public sealed class FonteApkLocal(string pasta) : IFonteApk
{
    public const string NomeArquivo = "CasaMetas.apk";

    public FonteApkLocal() : this(Path.Combine(AppContext.BaseDirectory, "app")) { }

    public string? Caminho => Path.Combine(pasta, NomeArquivo) is var c && File.Exists(c) ? c : null;

    public int? VersionCode
    {
        get
        {
            try
            {
                var texto = File.ReadAllText(Path.Combine(pasta, "versao.txt")).Trim();
                return int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }
}
