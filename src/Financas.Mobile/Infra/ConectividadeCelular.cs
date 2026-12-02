using Financas.Application.Sincronizacao.Celular;

namespace Financas.Mobile.Infra;

/// <summary>
/// Wi-Fi (ou cabo) ativo segundo o Android (permissão ACCESS_NETWORK_STATE). Só com dados móveis o PC de casa não está
/// ao alcance, e o sincronizador nem tenta a rede. Se a consulta falhar, considera que há rede (tenta como antes).
/// </summary>
public sealed class ConectividadeCelular : IConectividade
{
    public bool TemRedeLocal
    {
        get
        {
            try
            {
                var perfis = Connectivity.Current.ConnectionProfiles;
                return perfis.Contains(ConnectionProfile.WiFi) || perfis.Contains(ConnectionProfile.Ethernet);
            }
            catch (Exception ex)
            {
                Registro.Erro(ex, "Conectividade");
                return true;
            }
        }
    }
}
