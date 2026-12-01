using System.Windows;
using System.Windows.Controls;
using Financas.App.ViewModels;
using Financas.App.Views;
using Financas.Domain;
using Wpf.Ui;
using Wpf.Ui.Controls;
using Wpf.Ui.Extensions;
using Button = System.Windows.Controls.Button;

namespace Financas.App.Infra;

public sealed class Dialogos(IContentDialogService servico) : IDialogos
{
    public async Task<bool> ConfirmarAsync(string titulo, string msg)
    {
        var r = await servico.ShowSimpleDialogAsync(new SimpleContentDialogCreateOptions
        {
            Title = titulo,
            Content = msg,
            PrimaryButtonText = "Confirmar",
            CloseButtonText = "Cancelar",
        });
        return r == ContentDialogResult.Primary;
    }

    public async Task MostrarErroAsync(string msg)
    {
        await servico.ShowSimpleDialogAsync(new SimpleContentDialogCreateOptions
        {
            Title = "Erro",
            Content = msg,
            CloseButtonText = "Fechar",
        });
    }

    public async Task<EscopoAlteracao?> PerguntarEscopoAsync()
    {
        EscopoAlteracao? escolhido = null;
        var dialogo = new ContentDialog(servico.GetDialogHostEx())
        {
            Title = "Aplicar a quais lançamentos?",
            CloseButtonText = "Cancelar",
        };

        var painel = new StackPanel { MinWidth = 320 };
        void Adicionar(string texto, EscopoAlteracao escopo)
        {
            var botao = new Button
            {
                Content = texto,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 8),
            };
            botao.Click += (_, _) => { escolhido = escopo; dialogo.Hide(); };
            painel.Children.Add(botao);
        }
        Adicionar("Só este", EscopoAlteracao.SoEste);
        Adicionar("Este e os próximos", EscopoAlteracao.EsteEProximos);
        Adicionar("Todos", EscopoAlteracao.Todos);
        dialogo.Content = painel;

        await servico.ShowAsync(dialogo, CancellationToken.None);
        return escolhido;
    }

    public Task<bool> MostrarFormularioAsync(LancamentoFormularioViewModel formulario) =>
        MostrarModalAsync(formulario.Titulo, new LancamentoFormulario { DataContext = formulario },
            h => formulario.Concluido += h);

    public Task<bool> MostrarBaixaAsync(DarBaixaViewModel baixa) =>
        MostrarModalAsync(baixa.Titulo, new DarBaixaDialogo { DataContext = baixa },
            h => baixa.Concluido += h);

    public Task<bool> MostrarPersonalizarPainelAsync(PersonalizarPainelViewModel painel) =>
        MostrarModalAsync(painel.Titulo, new PersonalizarPainelDialogo { DataContext = painel },
            h => painel.Concluido += h);

    public Task<bool> MostrarCategoriaAsync(CategoriaFormularioViewModel formulario) =>
        MostrarModalAsync(formulario.Titulo, new CategoriaFormulario { DataContext = formulario },
            h => formulario.Concluido += h);

    public string? EscolherArquivoParaSalvar(string titulo, string nomeSugerido, string filtro)
    {
        var dialogo = new Microsoft.Win32.SaveFileDialog
        {
            Title = titulo, FileName = nomeSugerido, Filter = filtro, OverwritePrompt = true,
        };
        return dialogo.ShowDialog() == true ? dialogo.FileName : null;
    }

    public async Task<DateOnly?> PerguntarDataAsync(string titulo, string msg, DateOnly padrao)
    {
        var seletor = new DatePicker { SelectedDate = padrao.ToDateTime(TimeOnly.MinValue), Margin = new Thickness(0, 12, 0, 0) };
        var painel = new StackPanel { MinWidth = 320 };
        painel.Children.Add(new System.Windows.Controls.TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap });
        painel.Children.Add(seletor);

        var r = await servico.ShowSimpleDialogAsync(new SimpleContentDialogCreateOptions
        {
            Title = titulo,
            Content = painel,
            PrimaryButtonText = "Confirmar",
            CloseButtonText = "Cancelar",
        });
        return r == ContentDialogResult.Primary && seletor.SelectedDate is { } d ? DateOnly.FromDateTime(d) : null;
    }

    /// <summary>
    /// Exibe o conteúdo num ContentDialog sem botões próprios (o conteúdo traz Salvar/Cancelar).
    /// O diálogo fecha quando o ViewModel dispara Concluido, e o resultado é o valor enviado.
    /// </summary>
    private async Task<bool> MostrarModalAsync(string titulo, UIElement conteudo, Action<EventHandler<bool>> assinar)
    {
        var salvo = false;
        var dialogo = new ContentDialog(servico.GetDialogHostEx()) { Title = titulo, Content = conteudo, IsFooterVisible = false };
        assinar((_, ok) => { salvo = ok; dialogo.Hide(); });
        await servico.ShowAsync(dialogo, CancellationToken.None);
        return salvo;
    }
}
