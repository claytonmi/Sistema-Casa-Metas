using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.Infra;
using Financas.Application;
using Financas.Application.Categorias;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.App.ViewModels;

/// <summary>Formulário de categoria (nova ou edição): nome e cor da paleta fixa. O tipo só se escolhe na criação.</summary>
public partial class CategoriaFormularioViewModel(CategoriaService categorias) : ObservableObject
{
    /// <summary>Paleta fixa de 12 cores (as do seed mais extras).</summary>
    public static readonly IReadOnlyList<string> Paleta =
    [
        "#E57373", "#F06292", "#BA68C8", "#7986CB", "#64B5F6", "#4DB6AC",
        "#81C784", "#2E7D32", "#FFB74D", "#A1887F", "#1E88E5", "#00897B",
    ];

    private Guid _id;

    /// <summary>true = salvo; false = cancelado.</summary>
    public event EventHandler<bool>? Concluido;

    public IReadOnlyList<Opcao<TipoLancamento>> Tipos { get; } =
    [
        new(TipoLancamento.Despesa, "Despesa"),
        new(TipoLancamento.Recebimento, "Recebimento"),
    ];

    public IReadOnlyList<string> Cores => Paleta;
    public bool IsNovo { get; private set; } = true;
    public string Titulo => IsNovo ? "Nova categoria" : "Editar categoria";

    [ObservableProperty] private string _nome = "";
    [ObservableProperty] private TipoLancamento _tipo = TipoLancamento.Despesa;
    [ObservableProperty] private string _cor = Paleta[0];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemMensagemErro))] private string? _mensagemErro;
    [ObservableProperty] private bool _salvando;

    public bool TemMensagemErro => MensagemErro is not null;

    public void PrepararEdicao(Categoria c)
    {
        IsNovo = false;
        _id = c.Id;
        Nome = c.Nome;
        Tipo = c.Tipo;
        Cor = c.Cor;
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
            if (IsNovo) await categorias.CriarAsync(Nome, Tipo, Cor);
            else await categorias.AtualizarAsync(_id, Nome, Cor);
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
