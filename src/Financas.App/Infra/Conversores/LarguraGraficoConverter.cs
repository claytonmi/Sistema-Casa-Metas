using System.Globalization;
using System.Windows.Data;
using Financas.Domain;

namespace Financas.App.Infra.Conversores;

/// <summary>
/// (largura do contêiner, TamanhoGrafico) para largura do cartão: Inteiro ocupa a linha,
/// Metade ocupa metade. Num WrapPanel, a ordem é preservada e dois "Metade" seguidos formam uma linha.
/// </summary>
public sealed class LarguraGraficoConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        var largura = values.Length > 0 && values[0] is double w && w > 0 && !double.IsInfinity(w) ? w : 800;
        var tamanho = values.Length > 1 && values[1] is TamanhoGrafico t ? t : TamanhoGrafico.Metade;
        return tamanho == TamanhoGrafico.Inteiro ? Math.Floor(largura) : Math.Floor(largura / 2) - 1;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
