using System.Globalization;
using System.Text.RegularExpressions;

namespace Financas.Application.Formatacao;

public static partial class ValorParser
{
    [GeneratedRegex(@"^\d{1,3}(\.\d{3})+(,\d+)?$")]
    private static partial Regex Milhar();

    [GeneratedRegex(@"^\d+(,\d+)?$")]
    private static partial Regex Simples();

    // Um único ponto, sem vírgula, e o ponto não é seguido por exatamente 3 dígitos: o ponto é decimal.
    [GeneratedRegex(@"^\d+\.(\d{1,2}|\d{4,})$")]
    private static partial Regex PontoDecimal();

    /// <summary>Interpreta um valor monetário (aceita "R$" e espaços); exige valor maior que zero e arredonda para 2 casas.</summary>
    public static bool TryParse(string? texto, out decimal valor)
    {
        valor = 0;
        if (string.IsNullOrWhiteSpace(texto)) return false;

        var limpo = texto.Replace("R$", "", StringComparison.OrdinalIgnoreCase)
            .Replace("\u00A0", "").Replace(" ", "");

        string normalizado;
        if (Milhar().IsMatch(limpo)) normalizado = limpo.Replace(".", "").Replace(',', '.');
        else if (Simples().IsMatch(limpo)) normalizado = limpo.Replace(',', '.');
        else if (PontoDecimal().IsMatch(limpo)) normalizado = limpo;
        else return false;

        if (!decimal.TryParse(normalizado, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v))
            return false;

        v = Math.Round(v, 2, MidpointRounding.AwayFromZero);
        if (v <= 0) return false;
        valor = v;
        return true;
    }
}
