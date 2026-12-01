using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Financas.Infrastructure.Configuracoes;

/// <summary>decimal (reais) para long (centavos) e vice-versa.</summary>
public class CentavosConverter : ValueConverter<decimal, long>
{
    public CentavosConverter()
        : base(v => (long)Math.Round(v * 100m, MidpointRounding.AwayFromZero), c => c / 100m)
    {
    }
}
