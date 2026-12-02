using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.Infra;
using Financas.Application;
using Financas.Application.Usuarios;

namespace Financas.App.ViewModels;

/// <summary>Primeira execução: nome da família e do primeiro usuário (ambos obrigatórios).</summary>
public partial class ConfigurarFamiliaViewModel(FamiliaService familia) : ObservableObject
{
    public string Titulo => "Configurar família";

    /// <summary>true = configurada; false = o usuário escolheu sair.</summary>
    public event EventHandler<bool>? Concluido;

    [ObservableProperty] private string _nomeFamilia = "";
    [ObservableProperty] private string _nomeUsuario = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemMensagemErro))] private string? _mensagemErro;
    [ObservableProperty] private bool _salvando;

    public bool TemMensagemErro => MensagemErro is not null;

    [RelayCommand]
    private async Task ConfirmarAsync()
    {
        if (Salvando) return;
        Salvando = true;
        MensagemErro = null;
        try
        {
            await familia.ConfigurarAsync(NomeFamilia, NomeUsuario);
            Concluido?.Invoke(this, true);
        }
        catch (RegraNegocioException ex)
        {
            MensagemErro = ex.Message;
        }
        catch (Exception ex)
        {
            RegistroErros.Gravar(ex);
            MensagemErro = $"Não foi possível salvar: {ex.Message}";
        }
        finally
        {
            Salvando = false;
        }
    }

    [RelayCommand]
    private void Sair() => Concluido?.Invoke(this, false);
}
