using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels;

namespace Financas.Mobile.Views;

/// <summary>
/// Novo lançamento / editar, como folha que sobe de baixo (modal de fundo escurecido, aberto por
/// <see cref="INavegacao.AbrirFolhaAsync"/>). Fecha ao salvar, no ✕ ou no Voltar do Android (esses dois sem salvar),
/// descendo antes de sair. A rolagem do meio encolhe para o título e o "Salvar" caberem sempre na tela, inclusive com
/// o teclado aberto.
/// </summary>
public partial class LancamentoFormularioPage : ContentPage
{
    private const double FolgaTopo = 40; // a tela anterior aparece escurecida acima da folha
    private const double RolagemMinima = 120;
    private readonly LancamentoFormularioViewModel _vm;
    private bool _apareceu;
    private bool _fechando;

    public LancamentoFormularioPage(LancamentoFormularioViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
        Folha.TranslationY = 2000; // fora da tela até a animação de entrada
        Raiz.SizeChanged += (_, _) => AjustarAltura();
        Cabecalho.SizeChanged += (_, _) => AjustarAltura();
        Rodape.SizeChanged += (_, _) => AjustarAltura();
        vm.Concluido += async (_, _) => await FecharAnimadoAsync();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_apareceu) return;
        _apareceu = true;
        try
        {
            AjustarAltura();
            // Começa abaixo da tela mesmo numa folha alta (ou antes de medida): nada aparece antes da animação.
            Folha.TranslationY = Math.Max(Math.Max(Raiz.Height, Folha.Height), 2000);
            await Folha.TranslateToAsync(0, 0, 260, Easing.CubicOut);
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Formulario.Abrir");
            Folha.TranslationY = 0;
        }
    }

    /// <summary>Voltar do Android = ✕ (cancela sem salvar e desce a folha).</summary>
    protected override bool OnBackButtonPressed()
    {
        if (!_fechando) _vm.CancelarCommand.Execute(null);
        return true;
    }

    private void ValorGrande_Tocado(object? sender, TappedEventArgs e) => ValorEntrada.Focus();

    /// <summary>Altura máxima da rolagem = espaço da tela menos título, botão e folgas.</summary>
    private void AjustarAltura()
    {
        if (Raiz.Height <= 0) return;
        var ocupado = FolgaTopo + Folha.Padding.VerticalThickness + Cabecalho.Height + Rodape.Height + 2 * 12;
        var maximo = Math.Max(RolagemMinima, Raiz.Height - ocupado);
        if (Math.Abs(Rolagem.MaximumHeightRequest - maximo) > 0.5) Rolagem.MaximumHeightRequest = maximo;
    }

    private async Task FecharAnimadoAsync()
    {
        if (_fechando) return;
        _fechando = true;
        try
        {
            ValorEntrada.Unfocus();
            await Folha.TranslateToAsync(0, Folha.Height + 40, 200, Easing.CubicIn);
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Formulario.Descer");
        }
        try { await Fechar.FecharAsync(this); }
        catch (Exception ex) { Registro.Erro(ex, "Formulario.Fechar"); }

        // Não saiu da pilha (falha, ou outra tela por cima): a folha volta ao lugar e o ✕/Voltar funcionam de novo,
        // em vez de deixar a pessoa presa numa tela escurecida.
        if (Navigation.ModalStack.Contains(this))
        {
            Folha.TranslationY = 0;
            _fechando = false;
        }
    }
}

/// <summary>Tira a página do topo da pilha (modal ou da aba), se ela ainda estiver lá.</summary>
internal static class Fechar
{
    public static async Task FecharAsync(Page pagina)
    {
        if (IPlatformApplication.Current?.Services.GetService<INavegacao>() is { } nav) await nav.FecharAsync(pagina);
    }
}
