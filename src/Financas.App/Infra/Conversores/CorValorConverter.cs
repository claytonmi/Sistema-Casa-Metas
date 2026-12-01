using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace Financas.App.Infra.Conversores;

/// <summary>decimal para pincel: positivo verde, negativo vermelho, zero neutro.</summary>
public sealed class CorValorConverter : IValueConverter
{
    private static readonly Brush Positivo = Congelar(new SolidColorBrush(Color.FromRgb(0x2E, 0x9E, 0x5B)));
    private static readonly Brush Negativo = Congelar(new SolidColorBrush(Color.FromRgb(0xD1, 0x34, 0x38)));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is decimal d
            ? d > 0 ? Positivo : d < 0 ? Negativo : Brushes.Gray
            : Brushes.Gray;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static Brush Congelar(SolidColorBrush b) { b.Freeze(); return b; }
}
