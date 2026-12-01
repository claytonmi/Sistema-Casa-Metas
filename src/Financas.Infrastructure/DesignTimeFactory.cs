using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Financas.Infrastructure;

/// <summary>Usada apenas pelas ferramentas do EF (dotnet ef).</summary>
public class DesignTimeFactory : IDesignTimeDbContextFactory<FinancasDbContext>
{
    public FinancasDbContext CreateDbContext(string[] args)
    {
        var opcoes = new DbContextOptionsBuilder<FinancasDbContext>()
            .UseSqlite(FinancasDbContext.StringConexao("design-time.db"))
            .Options;
        return new FinancasDbContext(opcoes);
    }
}
