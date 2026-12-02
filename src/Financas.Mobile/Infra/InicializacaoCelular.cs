using Financas.Application.Sincronizacao.Celular;
using Financas.Infrastructure;

namespace Financas.Mobile.Infra;

/// <summary>
/// Prepara o processo para usar o banco: migrations e seed, e depois dispositivo e usuário que carimbam as alterações
/// (<see cref="SincronizadorCelular.CarregarAsync"/>). O app abrindo e o WorkManager (que pode iniciar o processo sem
/// tela) chamam <see cref="GarantirAsync"/>: roda uma vez por processo, nunca duas ao mesmo tempo, e depois de uma
/// falha a próxima chamada tenta de novo.
/// </summary>
public sealed class InicializacaoCelular(DbInicializador banco, SincronizadorCelular sincronizador)
{
    private readonly ExecucaoUnica _unica = new(async () =>
    {
        await banco.InicializarAsync();
        await sincronizador.CarregarAsync();
    });

    public Task GarantirAsync() => _unica.GarantirAsync();
}
