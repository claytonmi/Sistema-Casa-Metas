using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Usuarios;

public class UsuarioService(IUnitOfWorkFactory fabrica)
{
    public async Task<List<Usuario>> TodosAsync(bool incluirInativos)
    {
        await using var uow = await fabrica.CriarAsync();
        return (await uow.Usuarios.TodosAsync())
            .Where(u => incluirInativos || u.Ativo)
            .OrderBy(u => u.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<Guid> AdicionarAsync(string nome)
    {
        nome = ValidarNome(nome);
        await using var uow = await fabrica.CriarAsync();
        GarantirUnico(await uow.Usuarios.TodosAsync(), nome, null);
        var u = new Usuario { Id = Guid.NewGuid(), Nome = nome, Ativo = true };
        uow.Usuarios.Adicionar(u);
        await uow.SalvarAsync();
        return u.Id;
    }

    public async Task RenomearAsync(Guid id, string nome)
    {
        nome = ValidarNome(nome);
        await using var uow = await fabrica.CriarAsync();
        var todos = await uow.Usuarios.TodosAsync();
        var u = todos.FirstOrDefault(x => x.Id == id) ?? throw new RegraNegocioException("Usuário não encontrado.");
        GarantirUnico(todos, nome, id);
        u.Nome = nome;
        u.Intencao = IntencaoAlteracao.Normal;
        await uow.SalvarAsync();
    }

    public async Task DefinirAtivoAsync(Guid id, bool ativo)
    {
        await using var uow = await fabrica.CriarAsync();
        var todos = await uow.Usuarios.TodosAsync();
        var u = todos.FirstOrDefault(x => x.Id == id) ?? throw new RegraNegocioException("Usuário não encontrado.");
        if (!ativo && u.Ativo && !todos.Any(x => x.Ativo && x.Id != id))
            throw new RegraNegocioException("É preciso manter ao menos um usuário ativo.");
        if (ativo && !u.Ativo) GarantirUnico(todos, u.Nome, id);
        u.Ativo = ativo;
        u.Intencao = IntencaoAlteracao.Normal;
        await uow.SalvarAsync();
    }

    private static string ValidarNome(string? nome)
    {
        var n = (nome ?? "").Trim();
        if (n.Length == 0) throw new RegraNegocioException("Informe o nome.");
        return n;
    }

    /// <summary>Nome único entre os ativos, sem diferenciar maiúsculas.</summary>
    private static void GarantirUnico(List<Usuario> todos, string nome, Guid? ignorarId)
    {
        if (todos.Any(u => u.Ativo && u.Id != ignorarId &&
                           string.Equals(u.Nome.Trim(), nome, StringComparison.CurrentCultureIgnoreCase)))
            throw new RegraNegocioException("Já existe um usuário com este nome.");
    }
}
