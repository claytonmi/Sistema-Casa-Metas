using Financas.Application.Abstracoes;

namespace Financas.Application.Configuracoes;

public class ConfiguracaoService(IUnitOfWorkFactory fabrica)
{
    private const string ChaveTema = "Tema";

    public async Task<TemaApp> ObterTemaAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        var valor = await uow.Configuracoes.ObterAsync(ChaveTema);
        return Enum.TryParse<TemaApp>(valor, out var t) && Enum.IsDefined(t) && !int.TryParse(valor, out _)
            ? t : TemaApp.Sistema;
    }

    public async Task DefinirTemaAsync(TemaApp tema)
    {
        await using var uow = await fabrica.CriarAsync();
        await uow.Configuracoes.DefinirAsync(ChaveTema, tema.ToString());
        await uow.SalvarAsync();
    }
}
