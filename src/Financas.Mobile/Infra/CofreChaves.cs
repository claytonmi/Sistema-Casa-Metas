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
        catch (Exception ex) when (Permanente(ex))
        {
            // Valor que nunca mais vai ser lido (corrompido, ou cifrado com uma chave do Keystore que já não existe,
            // ex.: dados restaurados em outro aparelho): apaga, e o app pede para vincular de novo.
            Registro.Erro(ex, "CofreChaves.Ler (apagada)");
            try { SecureStorage.Default.Remove(Chave); } catch (Exception ex2) { Registro.Erro(ex2, "CofreChaves.Remover"); }
            return null;
        }
        catch (Exception ex)
        {
            // Falha passageira do Keystore: a chave continua lá; esta sincronização falha e a próxima tenta de novo.
            Registro.Erro(ex, "CofreChaves.Ler");
            return null;
        }
    }

    private static bool Permanente(Exception ex) => ex is FormatException
        or Javax.Crypto.AEADBadTagException or Javax.Crypto.BadPaddingException
        or Javax.Crypto.IllegalBlockSizeException or Java.Security.InvalidKeyException
        or Java.Security.UnrecoverableKeyException;

    public Task GravarAsync(byte[] chave) => SecureStorage.Default.SetAsync(Chave, Convert.ToBase64String(chave));
}
