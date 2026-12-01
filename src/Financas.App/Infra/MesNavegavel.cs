using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.Domain;

namespace Financas.App.Infra;

/// <summary>Mês selecionado, compartilhado entre Início e Lançamentos.</summary>
public partial class MesNavegavel : ObservableObject
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Titulo))]
    private int _ano;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Titulo))]
    private int _mes;

    public MesNavegavel(IRelogio relogio)
    {
        _ano = relogio.Hoje.Year;
        _mes = relogio.Hoje.Month;
        Anterior = new RelayCommand(() => Deslocar(-1));
        Proximo = new RelayCommand(() => Deslocar(1));
    }

    public IRelayCommand Anterior { get; }
    public IRelayCommand Proximo { get; }

    public string Titulo
    {
        get
        {
            var nome = PtBr.DateTimeFormat.GetMonthName(Mes);
            return $"{char.ToUpper(nome[0], PtBr)}{nome[1..]} {Ano}";
        }
    }

    private void Deslocar(int meses)
    {
        var d = new DateOnly(Ano, Mes, 1).AddMonths(meses);
        Ano = d.Year;
        Mes = d.Month;
    }
}
