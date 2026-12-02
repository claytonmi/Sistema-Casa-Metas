using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace Financas.Mobile.Views;

/// <summary>Enquanto o banco abre.</summary>
public sealed class CarregandoPage : ContentPage
{
    public CarregandoPage() =>
        Content = new ActivityIndicator { IsRunning = true, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
}

/// <summary>Erro ao abrir o banco: o app não segue sem ele.</summary>
public sealed class FalhaPage : ContentPage
{
    public FalhaPage(string mensagem) => Content = new Label
    {
        Text = mensagem, Margin = 24, VerticalOptions = LayoutOptions.Center, HorizontalTextAlignment = TextAlignment.Center
    };
}

/// <summary>Modal "Sincronizando…": cobre abas e botões e ignora o botão Voltar até a sincronização terminar.</summary>
public sealed class SincronizandoPage : ContentPage
{
    public SincronizandoPage()
    {
        BackgroundColor = Color.FromRgba(0, 0, 0, 0.6);
        Content = new VerticalStackLayout
        {
            Spacing = 16, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center,
            Children =
            {
                new ActivityIndicator { IsRunning = true, Color = Colors.White },
                new Label { Text = "Sincronizando…", TextColor = Colors.White, FontSize = 18 }
            }
        };
    }

    protected override bool OnBackButtonPressed() => true;
}

/// <summary>Câmera lendo só QR. Devolve o primeiro texto lido, ou null se o usuário voltar.</summary>
public sealed class LerQrPage : ContentPage
{
    private readonly TaskCompletionSource<string?> _resultado = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CameraBarcodeReaderView _camera;

    public Task<string?> Resultado => _resultado.Task;

    public LerQrPage()
    {
        Title = "Ler QR do computador";
        _camera = new CameraBarcodeReaderView
        {
            Options = new BarcodeReaderOptions { Formats = BarcodeFormat.QrCode, AutoRotate = true, Multiple = false },
            IsDetecting = true
        };
        _camera.BarcodesDetected += Detectou;

        var cancelar = new Button { Text = "Cancelar", Margin = 16 };
        cancelar.Clicked += async (_, _) => await FecharAsync(null);

        var grade = new Grid
        {
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)]
        };
        grade.Add(new Label
        {
            Text = "Aponte para o QR que aparece no computador, em Configurações → Família → Adicionar celular.",
            Margin = 16, HorizontalTextAlignment = TextAlignment.Center
        }, 0, 0);
        grade.Add(_camera, 0, 1);
        grade.Add(cancelar, 0, 2);
        Content = grade;
    }

    private void Detectou(object? sender, BarcodeDetectionEventArgs e)
    {
        var texto = e.Results?.FirstOrDefault(r => !string.IsNullOrEmpty(r.Value))?.Value;
        if (texto is null) return;
        MainThread.BeginInvokeOnMainThread(async () => await FecharAsync(texto));
    }

    private async Task FecharAsync(string? texto)
    {
        if (!_resultado.TrySetResult(texto)) return;
        _camera.IsDetecting = false;
        if (Navigation.ModalStack.Contains(this)) await Navigation.PopModalAsync();
    }

    protected override bool OnBackButtonPressed()
    {
        _ = FecharAsync(null);
        return true;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _camera.IsDetecting = false;
        _resultado.TrySetResult(null);
    }
}
