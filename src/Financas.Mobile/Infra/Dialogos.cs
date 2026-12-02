namespace Financas.Mobile.Infra;

public interface IDialogos
{
    Task<bool> ConfirmarAsync(string titulo, string mensagem, string sim, string nao);
    Task AvisarAsync(string titulo, string mensagem);
    /// <summary>Menu de opções; devolve o texto da opção tocada, ou null se cancelou.</summary>
    Task<string?> EscolherAsync(string titulo, IReadOnlyList<string> opcoes);
    /// <summary>Pede a câmera; se negada, explica para que serve e oferece abrir as configurações.</summary>
    Task<bool> GarantirCameraAsync();
}

public sealed class Dialogos(Navegacao navegacao) : IDialogos
{
    public const string ExplicacaoCamera =
        "O app usa a câmera só para ler o QR que aparece no computador, em \"Adicionar celular\".";

    private Page Pagina => navegacao.Janela?.Page ?? throw new InvalidOperationException("Sem janela.");

    public Task<bool> ConfirmarAsync(string titulo, string mensagem, string sim, string nao) =>
        MainThread.InvokeOnMainThreadAsync(() => Pagina.DisplayAlertAsync(titulo, mensagem, sim, nao));

    public Task AvisarAsync(string titulo, string mensagem) =>
        MainThread.InvokeOnMainThreadAsync(() => Pagina.DisplayAlertAsync(titulo, mensagem, "OK"));

    public Task<string?> EscolherAsync(string titulo, IReadOnlyList<string> opcoes) =>
        MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var escolha = await Pagina.DisplayActionSheetAsync(titulo, "Cancelar", null, [.. opcoes]);
            return escolha is not null && opcoes.Contains(escolha) ? escolha : null;
        });

    public Task<bool> GarantirCameraAsync() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        if (await Permissions.CheckStatusAsync<Permissions.Camera>() == PermissionStatus.Granted) return true;
        if (Permissions.ShouldShowRationale<Permissions.Camera>())
            await Pagina.DisplayAlertAsync("Câmera", ExplicacaoCamera, "OK");
        if (await Permissions.RequestAsync<Permissions.Camera>() == PermissionStatus.Granted) return true;

        var abrir = await Pagina.DisplayAlertAsync("Câmera não permitida",
            ExplicacaoCamera + " Sem ela não é possível vincular. Permita o acesso à câmera nas configurações do Android.",
            "Abrir configurações", "Agora não");
        if (abrir) AppInfo.Current.ShowSettingsUI();
        return false;
    });
}
