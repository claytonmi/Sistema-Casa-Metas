using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.Infra;
using Financas.Application;
using Financas.Application.Categorias;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.App.ViewModels;

public sealed class CategoriaItem(Categoria c)
{
    public Guid Id { get; } = c.Id;
    public string Nome { get; } = c.Nome;
    public string Cor { get; } = c.Cor;
    public bool Ativa { get; } = c.Ativa;
    public bool Inativa => !Ativa;
    public double Opacidade => Ativa ? 1.0 : 0.5;
    public string AcaoAtivarTexto => Ativa ? "Desativar" : "Ativar";
    public Categoria Origem { get; } = c;
}

public partial class CategoriasViewModel(
    CategoriaService categorias, IDialogos dialogos, Func<CategoriaFormularioViewModel> novoFormulario)
    : ObservableObject
{
    private int _versaoCarga;

    public ObservableCollection<CategoriaItem> Despesas { get; } = [];
    public ObservableCollection<CategoriaItem> Recebimentos { get; } = [];

    /// <summary>Recarrega as listas; cargas antigas que terminam depois são descartadas.</summary>
    public async Task CarregarAsync()
    {
        var versao = ++_versaoCarga;
        var todas = await categorias.TodasAsync();
        if (versao != _versaoCarga) return;

        Preencher(Despesas, todas.Where(c => c.Tipo == TipoLancamento.Despesa));
        Preencher(Recebimentos, todas.Where(c => c.Tipo == TipoLancamento.Recebimento));
    }

    private static void Preencher(ObservableCollection<CategoriaItem> destino, IEnumerable<Categoria> origem)
    {
        destino.Clear();
        foreach (var c in origem.OrderByDescending(c => c.Ativa).ThenBy(c => c.Nome, StringComparer.CurrentCultureIgnoreCase))
            destino.Add(new CategoriaItem(c));
    }

    [RelayCommand]
    private Task NovaAsync(string? tipo) => ExecutarAsync(async () =>
    {
        var form = novoFormulario();
        if (Enum.TryParse<TipoLancamento>(tipo, out var t)) form.Tipo = t;
        if (await dialogos.MostrarCategoriaAsync(form)) await CarregarAsync();
    });

    [RelayCommand]
    private Task EditarAsync(CategoriaItem item) => ExecutarAsync(async () =>
    {
        var form = novoFormulario();
        form.PrepararEdicao(item.Origem);
        if (await dialogos.MostrarCategoriaAsync(form)) await CarregarAsync();
    });

    [RelayCommand]
    private Task AlternarAtivaAsync(CategoriaItem item) => ExecutarAsync(async () =>
    {
        await categorias.DefinirAtivaAsync(item.Id, !item.Ativa);
        await CarregarAsync();
    });

    [RelayCommand]
    private Task ExcluirAsync(CategoriaItem item) => ExecutarAsync(async () =>
    {
        if (!await dialogos.ConfirmarAsync("Excluir categoria", $"Excluir \"{item.Nome}\"?")) return;
        try
        {
            await categorias.ExcluirAsync(item.Id);
        }
        catch (RegraNegocioException ex) when (ex.Message == CategoriaService.MensagemEmUso)
        {
            if (!item.Ativa)
                await dialogos.MostrarErroAsync("Esta categoria está em uso e já está desativada; ela não pode ser excluída.");
            else if (await dialogos.ConfirmarAsync("Categoria em uso", "Esta categoria está em uso e não pode ser excluída. Deseja desativá-la?"))
                await categorias.DefinirAtivaAsync(item.Id, false);
        }
        await CarregarAsync();
    });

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
