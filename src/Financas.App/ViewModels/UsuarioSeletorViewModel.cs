using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Financas.App.Infra;
using Financas.Application.Usuarios;

namespace Financas.App.ViewModels;

/// <summary>"Lançando como": usuários ativos e o usuário atual (barra de título).</summary>
public partial class UsuarioSeletorViewModel(
    UsuarioService usuarios, UsuarioAtualService atual, IDialogos dialogos) : ObservableObject
{
    private bool _carregando;

    public ObservableCollection<Opcao<Guid>> Usuarios { get; } = [];

    [ObservableProperty] private Guid _selecionado;

    /// <summary>Recarrega os ativos; se o atual ficou inválido, o serviço cai no primeiro ativo.</summary>
    public async Task CarregarAsync()
    {
        _carregando = true;
        try
        {
            await atual.CarregarAsync();
            var ativos = await usuarios.TodosAsync(false);
            // Zera antes de limpar e reatribui depois: assim o PropertyChanged sempre dispara e o ComboBox,
            // que perde o SelectedValue quando os itens saem, volta a selecionar o usuário atual.
            Selecionado = Guid.Empty;
            Usuarios.Clear();
            foreach (var u in ativos) Usuarios.Add(new Opcao<Guid>(u.Id, u.Nome));
            Selecionado = atual.UsuarioId;
        }
        finally { _carregando = false; }
    }

    partial void OnSelecionadoChanged(Guid value)
    {
        if (_carregando || value == Guid.Empty || value == atual.UsuarioId) return;
        _ = DefinirAsync(value);
    }

    private async Task DefinirAsync(Guid id)
    {
        try { await atual.DefinirAsync(id); }
        catch (Exception ex) { await dialogos.MostrarErroAsync($"Não foi possível trocar o usuário: {ex.Message}"); }
    }
}
