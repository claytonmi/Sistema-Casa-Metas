using Financas.Domain.Entidades;

namespace Financas.Application.Abstracoes;

public interface IUnitOfWorkFactory
{
    Task<IUnitOfWork> CriarAsync();
}

public interface IUnitOfWork : IAsyncDisposable
{
    ILancamentoRepository Lancamentos { get; }
    IRecorrenciaRepository Recorrencias { get; }
    ICategoriaRepository Categorias { get; }
    IPainelRepository Painel { get; }
    IConfiguracaoRepository Configuracoes { get; }
    IUsuarioRepository Usuarios { get; }
    IDispositivoRepository Dispositivos { get; }

    Task SalvarAsync();

    /// <summary>Executa a ação, salva e confirma numa transação; desfaz e relança em caso de exceção.</summary>
    Task ExecutarEmTransacaoAsync(Func<Task> acao);
}

public interface ILancamentoRepository
{
    Task<Lancamento?> ObterAsync(Guid id);
    /// <summary>Lançamentos com vencimento no período (inclusive), com Categoria carregada.</summary>
    Task<List<Lancamento>> DoPeriodoAsync(DateOnly inicio, DateOnly fim);
    Task<List<Lancamento>> DaRecorrenciaAsync(Guid recorrenciaId);
    /// <summary>Pendentes com vencimento menor ou igual a data.</summary>
    Task<List<Lancamento>> PendentesAteAsync(DateOnly data);
    Task<bool> ExisteComCategoriaAsync(Guid categoriaId);
    void Adicionar(Lancamento l);
    void AdicionarVarios(IEnumerable<Lancamento> l);
    void Remover(Lancamento l);
}

public interface IRecorrenciaRepository
{
    Task<Recorrencia?> ObterAsync(Guid id);
    /// <summary>FixoMensal com DataFim nula ou maior ou igual a data.</summary>
    Task<List<Recorrencia>> AtivasEmAsync(DateOnly data);
    Task<bool> ExisteComCategoriaAsync(Guid categoriaId);
    void Adicionar(Recorrencia r);
}

public interface ICategoriaRepository
{
    Task<List<Categoria>> TodasAsync();
    Task<Categoria?> ObterAsync(Guid id);
    void Adicionar(Categoria c);
    void Remover(Categoria c);
}

public interface IPainelRepository
{
    Task<List<PainelGrafico>> TodosAsync();
    void SubstituirTodos(IEnumerable<PainelGrafico> itens);
}

public interface IConfiguracaoRepository
{
    Task<string?> ObterAsync(string chave);
    Task DefinirAsync(string chave, string valor);
}

public interface IUsuarioRepository
{
    Task<List<Usuario>> TodosAsync();
    Task<Usuario?> ObterAsync(Guid id);
    void Adicionar(Usuario u);
}

public interface IDispositivoRepository
{
    Task<List<Dispositivo>> TodosAsync();
    Task<Dispositivo?> ObterAsync(Guid id);
    void Adicionar(Dispositivo d);
}
