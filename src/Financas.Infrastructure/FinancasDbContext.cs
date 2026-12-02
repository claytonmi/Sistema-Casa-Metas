using Financas.Domain.Entidades;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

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

    /// <summary>Transação aberta pelo interceptor de sincronização para a gravação em curso.</summary>
    internal IDbContextTransaction? TransacaoDoCarimbo { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FinancasDbContext).Assembly);

    /// <summary>
    /// Abre uma transação que já toma o bloqueio de escrita do SQLite (BEGIN IMMEDIATE), para que a alocação
    /// de versões e a gravação sejam atômicas entre contextos. Quem chama confirma/desfaz e fecha a conexão.
    /// </summary>
    public async Task<IDbContextTransaction> IniciarTransacaoImediataAsync(CancellationToken ct = default)
    {
        await Database.OpenConnectionAsync(ct);
        try
        {
            var tx = ((SqliteConnection)Database.GetDbConnection()).BeginTransaction(deferred: false);
            return await Database.UseTransactionAsync(tx, ct) ?? throw new InvalidOperationException("Transação não iniciada.");
        }
        catch
        {
            await Database.CloseConnectionAsync();
            throw;
        }
    }

    public IDbContextTransaction IniciarTransacaoImediata()
    {
        Database.OpenConnection();
        try
        {
            var tx = ((SqliteConnection)Database.GetDbConnection()).BeginTransaction(deferred: false);
            return Database.UseTransaction(tx) ?? throw new InvalidOperationException("Transação não iniciada.");
        }
        catch
        {
            Database.CloseConnection();
            throw;
        }
    }

    public static string StringConexao(string caminhoBanco) =>
        new SqliteConnectionStringBuilder { DataSource = caminhoBanco, Pooling = false }.ToString();
}
