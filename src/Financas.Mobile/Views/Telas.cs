using Microsoft.Maui.Controls.Shapes;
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
    public FalhaPage(string mensagem)
    {
        SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);
        var texto = new Label { Text = mensagem };
        texto.SetDynamicResource(StyleProperty, "FolhaTexto");
        var cartao = new Border { Content = texto, Margin = 20, VerticalOptions = LayoutOptions.Center };
        cartao.SetDynamicResource(StyleProperty, "AppCartao");
        Content = cartao;
    }
}

/// <summary>Modal "Sincronizando…": cobre abas e botões e ignora o botão Voltar até a sincronização terminar.</summary>
public sealed class SincronizandoPage : ContentPage
{
    public SincronizandoPage()
    {
        BackgroundColor = Color.FromRgba(0, 0, 0, 0.6);
        var cartao = new Border
        {
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Center,
            Padding = new Thickness(28, 22),
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    new ActivityIndicator { IsRunning = true },
                    new Label { Text = "Sincronizando…", FontSize = 16, FontAttributes = FontAttributes.Bold }
                }
            }
        };
        cartao.SetDynamicResource(StyleProperty, "AppCartao");
        Content = cartao;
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
        SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);
        _camera = new CameraBarcodeReaderView
        {
            Options = new BarcodeReaderOptions { Formats = BarcodeFormat.QrCode, AutoRotate = true, Multiple = false },
            IsDetecting = true
        };
        _camera.BarcodesDetected += Detectou;

        var cancelar = new Button { Text = "Cancelar" };
        cancelar.SetDynamicResource(StyleProperty, "AppBotaoSecundario");
        cancelar.Clicked += async (_, _) => await FecharAsync(null);

        var grade = new Grid
        {
            Padding = 16,
            RowSpacing = 12,
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)]
        };
        var cabecalho = new Label
        {
            Text = "Aponte a câmera para o QR do computador.",
            HorizontalTextAlignment = TextAlignment.Center
        };
        cabecalho.SetDynamicResource(StyleProperty, "FolhaTitulo");
        var guia = new Border
        {
            Stroke = new SolidColorBrush(Colors.White),
            StrokeThickness = 2,
            StrokeShape = new RoundRectangle { CornerRadius = 20 },
            WidthRequest = 160, HeightRequest = 160,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
            InputTransparent = true
        };
        var visor = new Grid { Children = { _camera, guia } };
        grade.Add(cabecalho, 0, 0);
        grade.Add(visor, 0, 1);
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
