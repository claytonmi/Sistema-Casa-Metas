using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.Infra;
using Financas.Application;
using Financas.Application.Usuarios;
using Financas.Domain.Entidades;

namespace Financas.App.ViewModels;

public sealed class UsuarioItem(Usuario u)
{
    public Guid Id { get; } = u.Id;
    public string Nome { get; } = u.Nome;
    public bool Ativo { get; } = u.Ativo;
    public bool Inativo => !Ativo;
    public double Opacidade => Ativo ? 1.0 : 0.5;
    public string AcaoAtivarTexto => Ativo ? "Desativar" : "Ativar";
    public Usuario Origem { get; } = u;
}

public sealed class DispositivoItem(Dispositivo d, string usuarioNome)
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    public Guid Id { get; } = d.Id;
    public string Nome { get; } = d.Nome;
    public string UsuarioNome { get; } = usuarioNome;

    /// <summary>"Última sincronização: dd/MM/yyyy HH:mm" (hora local) ou "Nunca".</summary>
    public string UltimaSincronizacaoTexto { get; } = d.UltimaSincronizacao is { } utc
        ? "Última sincronização: " + DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm", PtBr)
        : "Nunca";
}

/// <summary>Seção "Família" das Configurações: nome, usuários e celulares.</summary>
public partial class FamiliaViewModel(
    FamiliaService familia, UsuarioService usuarios, DispositivoService dispositivos,
    UsuarioSeletorViewModel seletor, IDialogos dialogos, Func<UsuarioFormularioViewModel> novoFormulario)
    : ObservableObject
{
    public ObservableCollection<UsuarioItem> Usuarios { get; } = [];
    public ObservableCollection<DispositivoItem> Celulares { get; } = [];

    [ObservableProperty] private string _nomeFamilia = "";
    public bool SemCelulares => Celulares.Count == 0;

    public async Task CarregarAsync()
    {
        try
        {
            NomeFamilia = (await familia.ObterAsync()).Nome;
        }
        catch (RegraNegocioException) { NomeFamilia = ""; }

        var todos = await usuarios.TodosAsync(true);
        Usuarios.Clear();
        foreach (var u in todos.OrderByDescending(u => u.Ativo)) Usuarios.Add(new UsuarioItem(u));

        var nomes = todos.ToDictionary(u => u.Id, u => u.Nome);
        var lista = await dispositivos.TodosAsync();
        Celulares.Clear();
        foreach (var d in lista) Celulares.Add(new DispositivoItem(d, nomes.GetValueOrDefault(d.UsuarioId, "")));
        OnPropertyChanged(nameof(SemCelulares));
    }

    [RelayCommand]
    private Task SalvarNomeAsync() => ExecutarAsync(async () =>
    {
        await familia.RenomearAsync(NomeFamilia);
        await CarregarAsync();
    });

    [RelayCommand]
    private Task AdicionarUsuarioAsync() => ExecutarAsync(async () =>
    {
        if (await dialogos.MostrarUsuarioAsync(novoFormulario())) await AtualizarTudoAsync();
    });

    [RelayCommand]
    private Task RenomearUsuarioAsync(UsuarioItem item) => ExecutarAsync(async () =>
    {
        var form = novoFormulario();
        form.PrepararEdicao(item.Origem);
        if (await dialogos.MostrarUsuarioAsync(form)) await AtualizarTudoAsync();
    });

    [RelayCommand]
    private Task AlternarAtivoAsync(UsuarioItem item) => ExecutarAsync(async () =>
    {
        await usuarios.DefinirAtivoAsync(item.Id, !item.Ativo);
        await AtualizarTudoAsync();
    });

    [RelayCommand]
    private Task DesvincularAsync(DispositivoItem item) => ExecutarAsync(async () =>
    {
        if (!await dialogos.ConfirmarAsync("Desvincular celular",
                $"Desvincular \"{item.Nome}\"? Ele deixará de sincronizar com este computador.")) return;
        await dispositivos.RevogarAsync(item.Id);
        await CarregarAsync();
    });

    private async Task AtualizarTudoAsync()
    {
        await CarregarAsync();
        await seletor.CarregarAsync();
    }

    private async Task ExecutarAsync(Func<Task> acao)
    {
        try
        {
            await acao();
        }
        catch (RegraNegocioException ex)
        {
            await dialogos.MostrarErroAsync(ex.Message);
            await CarregarAsync();
        }
    }
}
