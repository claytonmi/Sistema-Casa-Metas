using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Financas.Infrastructure.Repositorios;

internal class LancamentoRepository(FinancasDbContext db) : ILancamentoRepository
{
    public Task<Lancamento?> ObterIncluindoExcluidosAsync(Guid id) =>
        db.Lancamentos.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.Id == id);

    public Task<List<Lancamento>> AlteradosDesdeAsync(long versao) =>
        db.Lancamentos.IgnoreQueryFilters().Where(l => l.Versao > versao).OrderBy(l => l.Versao).ToListAsync();

    public Task<List<Lancamento>> PendentesEnvioAsync() =>
        db.Lancamentos.IgnoreQueryFilters().Where(l => l.PendenteEnvio).ToListAsync();

    public async Task<HashSet<Guid>> IdsExistentesAsync(IEnumerable<Guid> ids)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0) return [];
        return (await db.Lancamentos.IgnoreQueryFilters().Where(l => lista.Contains(l.Id)).Select(l => l.Id).ToListAsync()).ToHashSet();
    }

    public Task<Lancamento?> ObterAsync(Guid id) =>
        db.Lancamentos.Include(l => l.Categoria).FirstOrDefaultAsync(l => l.Id == id);

    public Task<List<Lancamento>> DoPeriodoAsync(DateOnly inicio, DateOnly fim) =>
        db.Lancamentos.Include(l => l.Categoria).Include(l => l.Recorrencia)
            .Where(l => l.DataVencimento >= inicio && l.DataVencimento <= fim)
            .OrderBy(l => l.DataVencimento).ThenBy(l => l.Descricao).ThenBy(l => l.Id)
            .ToListAsync();

    public Task<List<Lancamento>> DaRecorrenciaAsync(Guid recorrenciaId) =>
        db.Lancamentos.Where(l => l.RecorrenciaId == recorrenciaId)
            .OrderBy(l => l.DataVencimento).ThenBy(l => l.Descricao).ThenBy(l => l.Id)
            .ToListAsync();

    public async Task<List<Lancamento>> ParcelasAsync(IReadOnlyCollection<Guid> recorrenciaIds)
    {
        if (recorrenciaIds.Count == 0) return [];
        var ids = recorrenciaIds.Cast<Guid?>().ToList();
        return await db.Lancamentos.IgnoreQueryFilters().AsNoTracking()
            .Where(l => l.NumeroParcela != null && ids.Contains(l.RecorrenciaId))
            .ToListAsync();
    }

    public Task<List<Lancamento>> GeradosPendentesAsync() =>
        db.Lancamentos
            .Where(l => l.Gerado && l.Status == StatusLancamento.Pendente && l.RecorrenciaId != null)
            .ToListAsync();

    public Task<List<Lancamento>> PendentesAteAsync(DateOnly data) =>
        db.Lancamentos.Include(l => l.Categoria).Include(l => l.Recorrencia)
            .Where(l => l.Status == StatusLancamento.Pendente && l.DataVencimento <= data)
            .OrderBy(l => l.DataVencimento).ThenBy(l => l.Descricao).ThenBy(l => l.Id)
            .ToListAsync();

    public Task<bool> ExisteComCategoriaAsync(Guid categoriaId) =>
        db.Lancamentos.AnyAsync(l => l.CategoriaId == categoriaId);

    public void Adicionar(Lancamento l) => db.Lancamentos.Add(l);
    public void AdicionarVarios(IEnumerable<Lancamento> l) => db.Lancamentos.AddRange(l);
    public void Remover(Lancamento l) => l.Excluido = true;
}

internal class RecorrenciaRepository(FinancasDbContext db) : IRecorrenciaRepository
{
    public Task<Recorrencia?> ObterAsync(Guid id) => db.Recorrencias.FirstOrDefaultAsync(r => r.Id == id);
    public Task<Recorrencia?> ObterIncluindoExcluidosAsync(Guid id) => db.Recorrencias.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.Id == id);
    public Task<List<Recorrencia>> AlteradosDesdeAsync(long versao) =>
        db.Recorrencias.IgnoreQueryFilters().Where(r => r.Versao > versao).OrderBy(r => r.Versao).ToListAsync();

    public Task<List<Recorrencia>> PendentesEnvioAsync() =>
        db.Recorrencias.IgnoreQueryFilters().Where(r => r.PendenteEnvio).ToListAsync();

    public Task<List<Recorrencia>> AtivasEmAsync(DateOnly data) =>
        db.Recorrencias
            .Where(r => r.Tipo == TipoRecorrencia.FixoMensal && (r.DataFim == null || r.DataFim >= data))
            .ToListAsync();

    public Task<List<Recorrencia>> ParceladasAsync() =>
        db.Recorrencias.IgnoreQueryFilters().AsNoTracking().Where(r => r.Tipo == TipoRecorrencia.Parcelado).ToListAsync();

    public Task<bool> ExisteComCategoriaAsync(Guid categoriaId) => db.Recorrencias.AnyAsync(r => r.CategoriaId == categoriaId);

    public void Adicionar(Recorrencia r) => db.Recorrencias.Add(r);
}

internal class CategoriaRepository(FinancasDbContext db) : ICategoriaRepository
{
    public Task<List<Categoria>> TodasAsync() => db.Categorias.Where(c => !c.Excluido).OrderBy(c => c.Id).ToListAsync();
    public Task<Categoria?> ObterAsync(Guid id) => db.Categorias.Where(c => !c.Excluido).FirstOrDefaultAsync(c => c.Id == id);
    public Task<Categoria?> ObterIncluindoExcluidosAsync(Guid id) => db.Categorias.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == id);
    public Task<List<Categoria>> AlteradosDesdeAsync(long versao) =>
        db.Categorias.IgnoreQueryFilters().Where(c => c.Versao > versao).OrderBy(c => c.Versao).ToListAsync();
    public void Adicionar(Categoria c) => db.Categorias.Add(c);
    public void Remover(Categoria c) => c.Excluido = true;
}

internal class PainelRepository(FinancasDbContext db) : IPainelRepository
{
    public Task<List<PainelGrafico>> TodosAsync() => db.Painel.OrderBy(p => p.Ordem).ToListAsync();

    public void SubstituirTodos(IEnumerable<PainelGrafico> itens)
    {
        db.Painel.RemoveRange(db.Painel.ToList());
        db.Painel.AddRange(itens);
    }
}

internal class ConfiguracaoRepository(FinancasDbContext db) : IConfiguracaoRepository
{
    public async Task<string?> ObterAsync(string chave) =>
        (await db.Configuracoes.FindAsync(chave))?.Valor;

    public Task<string?> ObterSemRastrearAsync(string chave) =>
        db.Configuracoes.AsNoTracking().Where(c => c.Chave == chave).Select(c => (string?)c.Valor).FirstOrDefaultAsync();

    public async Task DefinirAsync(string chave, string valor)
    {
        var c = await db.Configuracoes.FindAsync(chave);
        if (c is null) db.Configuracoes.Add(new Configuracao { Chave = chave, Valor = valor });
        else c.Valor = valor;
    }
}

internal class UsuarioRepository(FinancasDbContext db) : IUsuarioRepository
{
    public Task<List<Usuario>> TodosAsync() => db.Usuarios.Where(u => !u.Excluido).OrderBy(u => u.Nome).ThenBy(u => u.Id).ToListAsync();
    public Task<Usuario?> ObterAsync(Guid id) => db.Usuarios.Where(u => !u.Excluido).FirstOrDefaultAsync(u => u.Id == id);
    public Task<Usuario?> ObterIncluindoExcluidosAsync(Guid id) => db.Usuarios.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == id);
    public Task<List<Usuario>> AlteradosDesdeAsync(long versao) =>
        db.Usuarios.IgnoreQueryFilters().Where(u => u.Versao > versao).OrderBy(u => u.Versao).ToListAsync();
    public void Adicionar(Usuario u) => db.Usuarios.Add(u);
}

internal class DispositivoRepository(FinancasDbContext db) : IDispositivoRepository
{
    public Task<List<Dispositivo>> TodosAsync() => db.Dispositivos.OrderBy(d => d.VinculadoEm).ThenBy(d => d.Id).ToListAsync();
    public Task<Dispositivo?> ObterAsync(Guid id) => db.Dispositivos.FirstOrDefaultAsync(d => d.Id == id);
    public void Adicionar(Dispositivo d) => db.Dispositivos.Add(d);
}
