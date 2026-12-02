using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Financas.App.Infra;

/// <summary>
/// Comportamento anexado: o controle que o recebe não "engole" a roda do mouse. Os gráficos do LiveCharts tratam o
/// MouseWheel (zoom) e marcam como tratado, então o ScrollViewer da página nunca o recebia com o ponteiro sobre eles.
/// Aqui o PreviewMouseWheel (que desce antes do tratamento do gráfico) é cancelado e o mesmo giro é reenviado ao pai.
/// </summary>
public static class RolagemRepassada
{
    public static readonly DependencyProperty AtivaProperty =
        DependencyProperty.RegisterAttached("Ativa", typeof(bool), typeof(RolagemRepassada),
            new PropertyMetadata(false, AoMudarAtiva));

    public static bool GetAtiva(DependencyObject o) => (bool)o.GetValue(AtivaProperty);
    public static void SetAtiva(DependencyObject o, bool v) => o.SetValue(AtivaProperty, v);

    private static void AoMudarAtiva(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement elemento) return;
        elemento.PreviewMouseWheel -= AoGirarRoda;
        if ((bool)e.NewValue) elemento.PreviewMouseWheel += AoGirarRoda;
    }

    private static void AoGirarRoda(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not DependencyObject origem) return;
        var pai = PaiVisual(origem);
        if (pai is null) return;
        e.Handled = true;
        pai.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender,
        });
    }

    private static UIElement? PaiVisual(DependencyObject o)
    {
        var atual = o;
        while (atual is not null)
        {
            atual = atual is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(atual)
                : LogicalTreeHelper.GetParent(atual);
            if (atual is UIElement ui) return ui;
        }
        return null;
    }
}
