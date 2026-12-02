using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Financas.App.ViewModels;

namespace Financas.App.Views;

public partial class LancamentosPage : Page
{
    private readonly LancamentosViewModel _vm;

    public LancamentosPage(LancamentosViewModel viewModel)
    {
        _vm = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        // Recarrega a cada vez que a página é exibida (os dados podem ter mudado em outra tela).
        Loaded += async (_, _) =>
        {
            _vm.PropertyChanged -= AoMudarVm;
            _vm.PropertyChanged += AoMudarVm;
            AtualizarSetas();
            AjustarColunas();
            await viewModel.CarregarAsync();
        };
        Unloaded += (_, _) => _vm.PropertyChanged -= AoMudarVm;
    }

    /// <summary>
    /// O DataGrid não ordena sozinho: a ordenação fica no view model (sobrevive às recargas da lista, que é limpa e
    /// preenchida de novo) e a seta do cabeçalho é desenhada a partir dele.
    /// </summary>
    private void Grade_Sorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        if (Enum.TryParse<ColunaLancamento>(e.Column.SortMemberPath, out var coluna))
            _vm.OrdenarPor(coluna);
    }

    private void AoMudarVm(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LancamentosViewModel.Ordenacao) or nameof(LancamentosViewModel.OrdemDecrescente))
            AtualizarSetas();
        else if (e.PropertyName == nameof(LancamentosViewModel.TemParcelado))
            AjustarColunas();
    }

    private void Linha_BotaoDireito(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGridRow linha) linha.IsSelected = true;
    }

    private void AtualizarSetas()
    {
        foreach (var c in Grade.Columns)
            c.SortDirection = Enum.TryParse<ColunaLancamento>(c.SortMemberPath, out var coluna) && coluna == _vm.Ordenacao
                ? _vm.OrdemDecrescente ? ListSortDirection.Descending : ListSortDirection.Ascending
                : null;
    }

    private void Grade_SizeChanged(object sender, SizeChangedEventArgs e) => AjustarColunas();

    /// <summary>
    /// "Valor total" só aparece quando alguma linha visível é parcelada. Ações nunca sai da tela: quando a soma das
    /// larguras mínimas não cabe, esconde primeiro "Por" e depois "Categoria"; a rolagem horizontal só aparece se nem
    /// assim couber.
    /// </summary>
    internal void AjustarColunas()
    {
        ColunaValorTotal.Visibility = _vm.TemParcelado ? Visibility.Visible : Visibility.Collapsed;
        var disponivel = Grade.ActualWidth - SystemParameters.VerticalScrollBarWidth - 4;
        if (disponivel <= 0) return;

        static double Minimo(DataGridColumn c) => c.Width.IsStar || c.Width.IsAuto ? c.MinWidth : c.Width.Value;
        var necessario = Grade.Columns.Where(c => c != ColunaPor && c != ColunaCategoria)
            .Where(c => c.Visibility == Visibility.Visible).Sum(Minimo) + Minimo(ColunaPor) + Minimo(ColunaCategoria);
        foreach (var opcional in new DataGridColumn[] { ColunaPor, ColunaCategoria })
        {
            var cabe = disponivel >= necessario;
            opcional.Visibility = cabe ? Visibility.Visible : Visibility.Collapsed;
            if (!cabe) necessario -= Minimo(opcional);
        }
    }
}
