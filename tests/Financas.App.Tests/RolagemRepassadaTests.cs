using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Financas.App.Infra;

namespace Financas.App.Tests;

public class RolagemRepassadaTests
{
    private static void EmSta(Action acao)
    {
        Exception? erro = null;
        var t = new Thread(() => { try { acao(); } catch (Exception e) { erro = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (erro is not null) throw erro;
    }

    private static MouseWheelEventArgs Giro() =>
        new(Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = UIElement.PreviewMouseWheelEvent };

    [Fact]
    public void Roda_sobre_controle_que_engole_o_giro_chega_ao_pai()
    {
        EmSta(() =>
        {
            var pai = new StackPanel();
            var filho = new Border();
            pai.Children.Add(filho);
            // Simula o gráfico: trata o MouseWheel e impede que suba.
            filho.MouseWheel += (_, e) => e.Handled = true;
            RolagemRepassada.SetAtiva(filho, true);
            var recebidoNoPai = 0;
            pai.MouseWheel += (_, _) => recebidoNoPai++;

            var args = Giro();
            args.Source = filho;
            filho.RaiseEvent(args);

            Assert.Equal(1, recebidoNoPai);
            Assert.True(args.Handled);
        });
    }

    [Fact]
    public void Sem_o_comportamento_o_giro_nao_chega_ao_pai()
    {
        EmSta(() =>
        {
            var pai = new StackPanel();
            var filho = new Border();
            pai.Children.Add(filho);
            filho.MouseWheel += (_, e) => e.Handled = true;
            var recebidoNoPai = 0;
            pai.MouseWheel += (_, _) => recebidoNoPai++;

            var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120)
                { RoutedEvent = UIElement.MouseWheelEvent, Source = filho };
            filho.RaiseEvent(args);

            Assert.Equal(0, recebidoNoPai);
        });
    }
}
