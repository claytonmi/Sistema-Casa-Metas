using System.Globalization;
using System.Windows.Data;

namespace Financas.App.Infra.Conversores;

/// <summary>decimal para "R$ 1.234,56".</summary>
public sealed class MoedaConverter : IValueConverter
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is decimal d ? d.ToString("C2", PtBr) : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
