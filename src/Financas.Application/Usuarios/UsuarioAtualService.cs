using Financas.Application.Abstracoes;

namespace Financas.Application.Usuarios;

public class UsuarioAtualService(IUnitOfWorkFactory fabrica) : IUsuarioAtual
{
    public const string Chave = "Usuario.Atual";
    private Guid _id;

    public Guid UsuarioId => _id != Guid.Empty
        ? _id : throw new InvalidOperationException("O usuário atual não foi carregado.");

    /// <summary>Lê o usuário salvo; se inexistente ou inativo, usa o primeiro ativo.</summary>
    public async Task CarregarAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        var ativos = (await uow.Usuarios.TodosAsync()).Where(u => u.Ativo).ToList();
        var salvo = await uow.Configuracoes.ObterAsync(Chave);
        var escolhido = Guid.TryParse(salvo, out var g) ? ativos.FirstOrDefault(u => u.Id == g) : null;
        escolhido ??= ativos.OrderBy(u => u.Nome, StringComparer.CurrentCultureIgnoreCase).FirstOrDefault()
            ?? throw new RegraNegocioException("Nenhum usuário cadastrado.");
        _id = escolhido.Id;
    }

    public async Task DefinirAsync(Guid id)
    {
        await using var uow = await fabrica.CriarAsync();
        var u = await uow.Usuarios.ObterAsync(id);
        if (u is null || !u.Ativo) throw new RegraNegocioException("Usuário inválido.");
        await uow.Configuracoes.DefinirAsync(Chave, id.ToString());
        await uow.SalvarAsync();
        _id = id;
    }
}
