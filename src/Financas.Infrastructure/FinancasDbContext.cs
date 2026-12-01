using Financas.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Financas.Infrastructure;

public class FinancasDbContext(DbContextOptions<FinancasDbContext> options) : DbContext(options)
{
    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Lancamento> Lancamentos => Set<Lancamento>();
    public DbSet<Recorrencia> Recorrencias => Set<Recorrencia>();
    public DbSet<PainelGrafico> Painel => Set<PainelGrafico>();
    public DbSet<Configuracao> Configuracoes => Set<Configuracao>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FinancasDbContext).Assembly);

    public static string StringConexao(string caminhoBanco) => $"Data Source={caminhoBanco};Pooling=False";
}
