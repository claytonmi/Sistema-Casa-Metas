using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain.Entidades;

namespace Financas.Mobile.ViewModels;

/// <summary>Quadradinho de categoria do formulário: ícone pelo nome (ou bolinha com a cor dela) e o nome embaixo.</summary>
public sealed partial class CategoriaOpcao : ObservableObject
{
    public CategoriaOpcao(Categoria categoria, Action<CategoriaOpcao> escolher)
    {
        Categoria = categoria;
        Glifo = IconesCelular.DaCategoria(VisualLancamentoCelular.IconeDe(categoria.Nome));
        Cor = Color.TryParse(categoria.Cor, out var cor) ? cor : Colors.Gray;
        EscolherCommand = new RelayCommand(() => escolher(this));
    }

    public Categoria Categoria { get; }
    public string Nome => Categoria.Nome;
    public string? Glifo { get; }
    public bool TemGlifo => Glifo is not null;
    public bool SemGlifo => Glifo is null;
    public Color Cor { get; }
    public IRelayCommand EscolherCommand { get; }

    [ObservableProperty] public partial bool Selecionada { get; set; }
}
