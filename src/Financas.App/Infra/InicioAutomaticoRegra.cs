using System.IO;

namespace Financas.App.Infra;

/// <summary>
/// Regras puras do início automático (valor <c>Run</c> do HKCU) e do argumento <c>--bandeja</c>.
/// O nome do valor é o mesmo que o instalador cria ([Registry] em installer\Financas.iss).
/// </summary>
public static class InicioAutomaticoRegra
{
    public const string ChaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string NomeValor = "Sistema Casa & Metas";
    public const string ArgumentoBandeja = "--bandeja";

    /// <summary>Linha de comando gravada no Run: <c>"&lt;exe&gt;" --bandeja</c>.</summary>
    public static string Comando(string exe) => $"\"{exe}\" {ArgumentoBandeja}";

    /// <summary>true se o comando do Run executa este <paramref name="exe"/> (aspas e caixa não importam).</summary>
    public static bool ApontaPara(string? comando, string exe)
    {
        var programa = ExtrairPrograma(comando);
        if (programa is null) return false;
        try
        {
            return string.Equals(Path.GetFullPath(programa), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false; // caminho inválido no registro: considera desligado
        }
    }

    /// <summary>Primeiro elemento da linha de comando: o trecho entre aspas ou, sem aspas, até o primeiro espaço.</summary>
    public static string? ExtrairPrograma(string? comando)
    {
        if (string.IsNullOrWhiteSpace(comando)) return null;
        var c = comando.Trim();
        if (c[0] == '"')
        {
            var fim = c.IndexOf('"', 1);
            return fim > 1 ? c[1..fim] : null;
        }
        var espaco = c.IndexOf(' ');
        return espaco < 0 ? c : c[..espaco];
    }

    /// <summary>true quando os argumentos pedem para iniciar escondido na bandeja.</summary>
    public static bool IniciarNaBandeja(IEnumerable<string> argumentos) =>
        argumentos.Any(a => string.Equals(a, ArgumentoBandeja, StringComparison.OrdinalIgnoreCase));
}
