using System.Security.Cryptography;
using Financas.Application.Abstracoes;
using Financas.Domain;

namespace Financas.Application.Usuarios;

public class FamiliaService(IUnitOfWorkFactory fabrica)
{
    public const string ChaveId = "Familia.Id";
    public const string ChaveNome = "Familia.Nome";
    public const string ChaveChave = "Familia.Chave";

    public async Task<bool> EstaConfiguradaAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        return await uow.Configuracoes.ObterAsync(ChaveId) is not null
            && await uow.Configuracoes.ObterAsync(ChaveChave) is not null;
    }

    /// <summary>Gera o Id e a chave uma única vez; chamadas seguintes só renomeiam. Dá nome ao usuário dono (Nome vazio).</summary>
    public async Task ConfigurarAsync(string nomeFamilia, string nomePrimeiroUsuario)
    {
        var familia = Validar(nomeFamilia, "Informe o nome da família.");
        var usuario = Validar(nomePrimeiroUsuario, "Informe o seu nome.");
        await using var uow = await fabrica.CriarAsync();
        if (await uow.Configuracoes.ObterAsync(ChaveId) is null)
            await uow.Configuracoes.DefinirAsync(ChaveId, Guid.NewGuid().ToString());
        if (await uow.Configuracoes.ObterAsync(ChaveChave) is null)
            await uow.Configuracoes.DefinirAsync(ChaveChave, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        await uow.Configuracoes.DefinirAsync(ChaveNome, familia);

        var dono = (await uow.Usuarios.TodosAsync()).FirstOrDefault(u => u.Nome == "");
        if (dono is not null)
        {
            dono.Nome = usuario;
            dono.Intencao = IntencaoAlteracao.Normal;
        }
        await uow.SalvarAsync();
    }

    public async Task<(Guid Id, string Nome)> ObterAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        var id = await uow.Configuracoes.ObterAsync(ChaveId);
        if (id is null || !Guid.TryParse(id, out var guid)) throw new RegraNegocioException("A família ainda não foi configurada.");
        return (guid, await uow.Configuracoes.ObterAsync(ChaveNome) ?? "");
    }

    public async Task<byte[]> ObterChaveAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        var chave = await uow.Configuracoes.ObterAsync(ChaveChave)
            ?? throw new RegraNegocioException("A família ainda não foi configurada.");
        return Convert.FromBase64String(chave);
    }

    public async Task RenomearAsync(string nome)
    {
        nome = Validar(nome, "Informe o nome da família.");
        await using var uow = await fabrica.CriarAsync();
        await uow.Configuracoes.DefinirAsync(ChaveNome, nome);
        await uow.SalvarAsync();
    }

    private static string Validar(string? valor, string mensagem)
    {
        var v = (valor ?? "").Trim();
        if (v.Length == 0) throw new RegraNegocioException(mensagem);
        return v;
    }
}
