using Financas.Application.Abstracoes;
using Financas.Domain.Entidades;

namespace Financas.Application.Usuarios;

public class DispositivoService(IUnitOfWorkFactory fabrica)
{
    /// <summary>Celulares vinculados (não revogados), pelo mais antigo.</summary>
    public async Task<List<Dispositivo>> TodosAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        return (await uow.Dispositivos.TodosAsync()).Where(d => !d.Revogado).OrderBy(d => d.VinculadoEm).ToList();
    }

    public async Task RevogarAsync(Guid id)
    {
        await using var uow = await fabrica.CriarAsync();
        var d = await uow.Dispositivos.ObterAsync(id) ?? throw new RegraNegocioException("Celular não encontrado.");
        d.Revogado = true;
        await uow.SalvarAsync();
    }
}
