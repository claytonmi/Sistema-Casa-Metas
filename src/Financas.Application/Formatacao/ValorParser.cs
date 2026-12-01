using System.Globalization;

namespace Financas.Application.Formatacao;

public static class ValorParser
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Interpreta um valor monetário pt-BR (aceita "R$" e espaços); exige valor maior que zero e arredonda para 2 casas.</summary>
    public static bool TryParse(string? texto, out decimal valor)
    {
        valor = 0;
        if (string.IsNullOrWhiteSpace(texto)) return false;

        var limpo = texto.Replace("R$", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" ", "").Replace(" ", "");
        if (!decimal.TryParse(limpo, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint, PtBr, out var v))
            return false;

        v = Math.Round(v, 2, MidpointRounding.AwayFromZero);
        if (v <= 0) return false;
        valor = v;
        return true;
    }
}
