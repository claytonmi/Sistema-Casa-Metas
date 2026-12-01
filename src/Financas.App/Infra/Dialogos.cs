using System.Windows;
using System.Windows.Controls;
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
}
