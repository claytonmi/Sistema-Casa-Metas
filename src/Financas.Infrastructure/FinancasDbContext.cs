using Financas.Domain.Entidades;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Financas.Infrastructure;

public class FinancasDbContext(DbContextOptions<FinancasDbContext> options) : DbContext(options)
{
    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Lancamento> Lancamentos => Set<Lancamento>();
    public DbSet<Recorrencia> Recorrencias => Set<Recorrencia>();
    public DbSet<PainelGrafico> Painel => Set<PainelGrafico>();
    public DbSet<Configuracao> Configuracoes => Set<Configuracao>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Dispositivo> Dispositivos => Set<Dispositivo>();

    /// <summary>Quando verdadeiro, o interceptor preserva os carimbos recebidos de outro dispositivo.</summary>
    public bool AplicandoRemoto { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FinancasDbContext).Assembly);

    public static string StringConexao(string caminhoBanco) =>
        new SqliteConnectionStringBuilder { DataSource = caminhoBanco, Pooling = false }.ToString();
}
