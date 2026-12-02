using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Financas.Infrastructure.Repositorios;

internal class LancamentoRepository(FinancasDbContext db) : ILancamentoRepository
{
    public Task<Lancamento?> ObterAsync(Guid id) =>
        db.Lancamentos.Include(l => l.Categoria).FirstOrDefaultAsync(l => l.Id == id);

    public Task<List<Lancamento>> DoPeriodoAsync(DateOnly inicio, DateOnly fim) =>
        db.Lancamentos.Include(l => l.Categoria).Include(l => l.Recorrencia)
            .Where(l => l.DataVencimento >= inicio && l.DataVencimento <= fim)
            .OrderBy(l => l.DataVencimento).ThenBy(l => l.Id)
            .ToListAsync();

    public Task<List<Lancamento>> DaRecorrenciaAsync(Guid recorrenciaId) =>
        db.Lancamentos.Where(l => l.RecorrenciaId == recorrenciaId)
            .OrderBy(l => l.DataVencimento).ThenBy(l => l.Id)
            .ToListAsync();

    public Task<List<Lancamento>> PendentesAteAsync(DateOnly data) =>
        db.Lancamentos.Include(l => l.Categoria).Include(l => l.Recorrencia)
            .Where(l => l.Status == StatusLancamento.Pendente && l.DataVencimento <= data)
            .OrderBy(l => l.DataVencimento).ThenBy(l => l.Id)
            .ToListAsync();

    public Task<bool> ExisteComCategoriaAsync(Guid categoriaId) =>
        db.Lancamentos.AnyAsync(l => l.CategoriaId == categoriaId);

    public void Adicionar(Lancamento l) => db.Lancamentos.Add(l);
    public void AdicionarVarios(IEnumerable<Lancamento> l) => db.Lancamentos.AddRange(l);
    public void Remover(Lancamento l) => db.Lancamentos.Remove(l);
}

internal class RecorrenciaRepository(FinancasDbContext db) : IRecorrenciaRepository
{
    public Task<Recorrencia?> ObterAsync(Guid id) => db.Recorrencias.FirstOrDefaultAsync(r => r.Id == id);

    public Task<List<Recorrencia>> AtivasEmAsync(DateOnly data) =>
        db.Recorrencias
            .Where(r => r.Tipo == TipoRecorrencia.FixoMensal && (r.DataFim == null || r.DataFim >= data))
            .ToListAsync();

    public Task<bool> ExisteComCategoriaAsync(Guid categoriaId) => db.Recorrencias.AnyAsync(r => r.CategoriaId == categoriaId);

    public void Adicionar(Recorrencia r) => db.Recorrencias.Add(r);
}

internal class CategoriaRepository(FinancasDbContext db) : ICategoriaRepository
{
    public Task<List<Categoria>> TodasAsync() => db.Categorias.OrderBy(c => c.Id).ToListAsync();
    public Task<Categoria?> ObterAsync(Guid id) => db.Categorias.FirstOrDefaultAsync(c => c.Id == id);
    public void Adicionar(Categoria c) => db.Categorias.Add(c);
    public void Remover(Categoria c) => db.Categorias.Remove(c);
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

    public async Task DefinirAsync(string chave, string valor)
    {
        var c = await db.Configuracoes.FindAsync(chave);
        if (c is null) db.Configuracoes.Add(new Configuracao { Chave = chave, Valor = valor });
        else c.Valor = valor;
    }
}

internal class UsuarioRepository(FinancasDbContext db) : IUsuarioRepository
{
    public Task<List<Usuario>> TodosAsync() => db.Usuarios.OrderBy(u => u.Nome).ThenBy(u => u.Id).ToListAsync();
    public Task<Usuario?> ObterAsync(Guid id) => db.Usuarios.FirstOrDefaultAsync(u => u.Id == id);
    public void Adicionar(Usuario u) => db.Usuarios.Add(u);
}

internal class DispositivoRepository(FinancasDbContext db) : IDispositivoRepository
{
    public Task<List<Dispositivo>> TodosAsync() => db.Dispositivos.OrderBy(d => d.VinculadoEm).ThenBy(d => d.Id).ToListAsync();
    public Task<Dispositivo?> ObterAsync(Guid id) => db.Dispositivos.FirstOrDefaultAsync(d => d.Id == id);
    public void Adicionar(Dispositivo d) => db.Dispositivos.Add(d);
}
