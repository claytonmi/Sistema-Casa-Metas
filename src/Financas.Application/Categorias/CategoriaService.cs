using System.Text.RegularExpressions;
using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Categorias;

public partial class CategoriaService(IUnitOfWorkFactory fabrica)
{
    public const string MensagemEmUso = "Categoria em uso. Desative-a em vez de excluir.";

    public async Task<List<Categoria>> TodasAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        return await uow.Categorias.TodasAsync();
    }

    /// <summary>Ativas do tipo, mais <paramref name="incluirCategoriaId"/> mesmo se inativa; por nome.</summary>
    public async Task<List<Categoria>> ListarParaSelecaoAsync(TipoLancamento tipo, Guid? incluirCategoriaId = null)
    {
        var todas = await TodasAsync();
        return todas
            .Where(c => (c.Tipo == tipo && c.Ativa) || (incluirCategoriaId is { } id && c.Id == id))
            .OrderBy(c => c.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<Guid> CriarAsync(string nome, TipoLancamento tipo, string cor)
    {
        nome = ValidarNome(nome);
        cor = ValidarCor(cor);
        await using var uow = await fabrica.CriarAsync();
        var todas = await uow.Categorias.TodasAsync();
        GarantirUnico(todas, nome, tipo, null);
        var c = new Categoria { Id = Guid.NewGuid(), Nome = nome, Tipo = tipo, Cor = cor, Ativa = true };
        uow.Categorias.Adicionar(c);
        await uow.SalvarAsync();
        return c.Id;
    }

    public async Task AtualizarAsync(Guid id, string nome, string cor)
    {
        nome = ValidarNome(nome);
        cor = ValidarCor(cor);
        await using var uow = await fabrica.CriarAsync();
        var c = await uow.Categorias.ObterAsync(id) ?? throw new RegraNegocioException("Categoria não encontrada.");
        GarantirUnico(await uow.Categorias.TodasAsync(), nome, c.Tipo, id);
        c.Nome = nome;
        c.Cor = cor;
        c.Intencao = IntencaoAlteracao.Normal;
        await uow.SalvarAsync();
    }

    public async Task DefinirAtivaAsync(Guid id, bool ativa)
    {
        await using var uow = await fabrica.CriarAsync();
        var c = await uow.Categorias.ObterAsync(id) ?? throw new RegraNegocioException("Categoria não encontrada.");
        c.Ativa = ativa;
        c.Intencao = IntencaoAlteracao.Normal;
        await uow.SalvarAsync();
    }

    public async Task ExcluirAsync(Guid id)
    {
        await using var uow = await fabrica.CriarAsync();
        var c = await uow.Categorias.ObterAsync(id) ?? throw new RegraNegocioException("Categoria não encontrada.");
        if (await uow.Lancamentos.ExisteComCategoriaAsync(id) || await uow.Recorrencias.ExisteComCategoriaAsync(id))
            throw new RegraNegocioException(MensagemEmUso);
        c.Intencao = IntencaoAlteracao.Exclusao;
        uow.Categorias.Remover(c);
        await uow.SalvarAsync();
    }

    private static string ValidarNome(string? nome)
    {
        var n = (nome ?? "").Trim();
        if (n.Length == 0) throw new RegraNegocioException("Informe o nome.");
        return n;
    }

    private static string ValidarCor(string? cor)
    {
        var c = (cor ?? "").Trim();
        if (!CorRegex().IsMatch(c)) throw new RegraNegocioException("Cor inválida.");
        return c;
    }

    private static void GarantirUnico(List<Categoria> todas, string nome, TipoLancamento tipo, Guid? ignorarId)
    {
        if (todas.Any(c => c.Tipo == tipo && c.Id != ignorarId &&
                           string.Equals(c.Nome.Trim(), nome, StringComparison.CurrentCultureIgnoreCase)))
            throw new RegraNegocioException("Já existe uma categoria com este nome.");
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex CorRegex();
}
