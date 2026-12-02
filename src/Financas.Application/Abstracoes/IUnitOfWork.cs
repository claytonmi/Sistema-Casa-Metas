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

    /// <summary>Quando verdadeiro, a gravação preserva os carimbos (AlteradoEm, dispositivo, Gerado, PendenteEnvio, Intencao) recebidos de outro dispositivo.</summary>
    bool AplicandoRemoto { get; set; }

    Task SalvarAsync();

    /// <summary>
    /// Apaga de verdade (DELETE) lançamentos, recorrências, categorias, usuários e dispositivos. Só para o celular
    /// que passa a outra família: dados de uma família nunca podem sincronizar para outra.
    /// </summary>
    Task ApagarDadosSincronizaveisAsync();

    /// <summary>Executa a ação, salva e confirma numa transação; desfaz e relança em caso de exceção.</summary>
    Task ExecutarEmTransacaoAsync(Func<Task> acao);
}

public interface ILancamentoRepository
{
    Task<Lancamento?> ObterAsync(Guid id);
    /// <summary>Ignora o filtro de excluídos.</summary>
    Task<Lancamento?> ObterIncluindoExcluidosAsync(Guid id);
    /// <summary>Itens com Versao maior que a informada, inclusive excluídos, por Versao.</summary>
    Task<List<Lancamento>> AlteradosDesdeAsync(long versao);
    /// <summary>Marcados para envio ao PC (só no celular), inclusive excluídos.</summary>
    Task<List<Lancamento>> PendentesEnvioAsync();
    /// <summary>Dos ids informados, os que existem no banco, inclusive excluídos.</summary>
    Task<HashSet<Guid>> IdsExistentesAsync(IEnumerable<Guid> ids);
    /// <summary>Lançamentos com vencimento no período (inclusive), com Categoria carregada.</summary>
    Task<List<Lancamento>> DoPeriodoAsync(DateOnly inicio, DateOnly fim);
    Task<List<Lancamento>> DaRecorrenciaAsync(Guid recorrenciaId);
    /// <summary>Parcelas (NumeroParcela preenchido) das recorrências informadas, inclusive excluídas, sem rastrear.</summary>
    Task<List<Lancamento>> ParcelasAsync(IReadOnlyCollection<Guid> recorrenciaIds);
    /// <summary>Ocorrências geradas (nunca editadas), pendentes e não excluídas, de qualquer recorrência.</summary>
    Task<List<Lancamento>> GeradosPendentesAsync();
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
    Task<Recorrencia?> ObterIncluindoExcluidosAsync(Guid id);
    Task<List<Recorrencia>> AlteradosDesdeAsync(long versao);
    /// <summary>Marcadas para envio ao PC (só no celular), inclusive excluídas.</summary>
    Task<List<Recorrencia>> PendentesEnvioAsync();
    /// <summary>FixoMensal com DataFim nula ou maior ou igual a data.</summary>
    Task<List<Recorrencia>> AtivasEmAsync(DateOnly data);
    /// <summary>Todas as regras de parcelado, inclusive excluídas, sem rastrear.</summary>
    Task<List<Recorrencia>> ParceladasAsync();
    Task<bool> ExisteComCategoriaAsync(Guid categoriaId);
    void Adicionar(Recorrencia r);
}

public interface ICategoriaRepository
{
    Task<List<Categoria>> TodasAsync();
    Task<Categoria?> ObterAsync(Guid id);
    Task<Categoria?> ObterIncluindoExcluidosAsync(Guid id);
    Task<List<Categoria>> AlteradosDesdeAsync(long versao);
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
    /// <summary>Lê direto do banco, sem rastrear (para valores que o banco altera por SQL, como Sync.UltimaVersao).</summary>
    Task<string?> ObterSemRastrearAsync(string chave);
    Task DefinirAsync(string chave, string valor);
}

public interface IUsuarioRepository
{
    Task<List<Usuario>> TodosAsync();
    Task<Usuario?> ObterAsync(Guid id);
    Task<Usuario?> ObterIncluindoExcluidosAsync(Guid id);
    Task<List<Usuario>> AlteradosDesdeAsync(long versao);
    void Adicionar(Usuario u);
}

public interface IDispositivoRepository
{
    Task<List<Dispositivo>> TodosAsync();
    Task<Dispositivo?> ObterAsync(Guid id);
    void Adicionar(Dispositivo d);
}
