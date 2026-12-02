using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.Infra;
using Financas.Application;
using Financas.Application.Usuarios;
using Financas.Domain.Entidades;

namespace Financas.App.ViewModels;

/// <summary>Formulário de usuário (novo ou renomear).</summary>
public partial class UsuarioFormularioViewModel(UsuarioService usuarios) : ObservableObject
{
    private Guid _id;

    /// <summary>true = salvo; false = cancelado.</summary>
    public event EventHandler<bool>? Concluido;

    public bool IsNovo { get; private set; } = true;
    public string Titulo => IsNovo ? "Novo usuário" : "Renomear usuário";

    [ObservableProperty] private string _nome = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemMensagemErro))] private string? _mensagemErro;
    [ObservableProperty] private bool _salvando;

    public bool TemMensagemErro => MensagemErro is not null;

    public void PrepararEdicao(Usuario u)
    {
        IsNovo = false;
        _id = u.Id;
        Nome = u.Nome;
        OnPropertyChanged(nameof(IsNovo));
        OnPropertyChanged(nameof(Titulo));
    }

    [RelayCommand]
    private async Task SalvarAsync()
    {
        if (Salvando) return;
        Salvando = true;
        MensagemErro = null;
        try
        {
            if (IsNovo) await usuarios.AdicionarAsync(Nome);
            else await usuarios.RenomearAsync(_id, Nome);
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
    private void Cancelar() => Concluido?.Invoke(this, false);
}
