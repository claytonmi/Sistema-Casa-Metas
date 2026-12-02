using Financas.Application.Sincronizacao.Celular;

namespace Financas.Mobile.Infra;

/// <summary>Chave do dispositivo no armazenamento seguro do Android (Keystore), em base64.</summary>
public sealed class CofreChaves : ICofreChaves
{
    public const string Chave = "casametas.chave_dispositivo";

    public async Task<byte[]?> LerAsync()
    {
        try
        {
            var texto = await SecureStorage.Default.GetAsync(Chave);
            return string.IsNullOrEmpty(texto) ? null : Convert.FromBase64String(texto);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Keystore ilegível (ex.: dados restaurados em outro aparelho): sem chave, o app pede para vincular de novo.
            SecureStorage.Default.Remove(Chave);
            return null;
        }
    }

    public Task GravarAsync(byte[] chave) => SecureStorage.Default.SetAsync(Chave, Convert.ToBase64String(chave));
}
