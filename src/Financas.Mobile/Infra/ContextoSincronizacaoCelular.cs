using Financas.Application.Sincronizacao.Celular;
using Financas.Infrastructure.Sincronizacao;

namespace Financas.Mobile.Infra;

/// <summary>Liga o dispositivo vinculado ao contexto que carimba as gravações (AlteradoPorDispositivo).</summary>
public sealed class ContextoSincronizacaoCelular(ContextoSincronizacao contexto) : IDispositivoLocal
{
    public void Definir(Guid? dispositivoId) => contexto.DispositivoId = dispositivoId;
}
