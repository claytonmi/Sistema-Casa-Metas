namespace Financas.Domain.Regras;

public static class Datas
{
    /// <summary>Cria a data limitando o dia ao último dia do mês (ex.: 31/02 vira 28/02).</summary>
    public static DateOnly NoDia(int ano, int mes, int dia)
        => new(ano, mes, Math.Min(dia, DateTime.DaysInMonth(ano, mes)));

    public static DateOnly PrimeiroDia(DateOnly d) => new(d.Year, d.Month, 1);

    public static DateOnly UltimoDia(DateOnly d) => NoDia(d.Year, d.Month, 31);
}
