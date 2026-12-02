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
    // Um único diálogo por vez: um segundo ShowAsync sobre um ContentDialog aberto falha ou trava.
    private readonly SemaphoreSlim _guarda = new(1, 1);

    private async Task<ContentDialogResult> ExibirAsync(SimpleContentDialogCreateOptions opcoes)
    {
        await _guarda.WaitAsync();
        try { return await servico.ShowSimpleDialogAsync(opcoes); }
        finally { _guarda.Release(); }
    }

    public async Task<bool> ConfirmarAsync(string titulo, string msg)
    {
        var r = await ExibirAsync(new SimpleContentDialogCreateOptions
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
        // Se já há um diálogo aberto (possivelmente o que originou o erro), esperar por ele travaria:
        // cai para uma MessageBox modal da janela principal.
        if (!await _guarda.WaitAsync(0))
        {
            var dono = System.Windows.Application.Current?.MainWindow;
            if (dono is not null)
                System.Windows.MessageBox.Show(dono, msg, "Sistema Casa & Metas", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            else
                System.Windows.MessageBox.Show(msg, "Sistema Casa & Metas", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            return;
        }
        try
        {
            await servico.ShowSimpleDialogAsync(new SimpleContentDialogCreateOptions
            {
                Title = "Erro",
                Content = msg,
                CloseButtonText = "Fechar",
            });
        }
        finally { _guarda.Release(); }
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

        await _guarda.WaitAsync();
        try { await servico.ShowAsync(dialogo, CancellationToken.None); }
        finally { _guarda.Release(); }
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

    public Task<bool> MostrarUsuarioAsync(UsuarioFormularioViewModel formulario) =>
        MostrarModalAsync(formulario.Titulo, new UsuarioFormulario { DataContext = formulario },
            h => formulario.Concluido += h);

    public Task<bool> MostrarConfigurarFamiliaAsync(ConfigurarFamiliaViewModel formulario) =>
        MostrarModalAsync(formulario.Titulo, new ConfigurarFamiliaDialogo { DataContext = formulario },
            h => formulario.Concluido += h);

    public async Task<bool> MostrarAdicionarCelularAsync(AdicionarCelularViewModel adicionar)
    {
        try
        {
            return await MostrarModalAsync(adicionar.Titulo, new AdicionarCelularDialogo { DataContext = adicionar },
                h => adicionar.Concluido += h);
        }
        finally
        {
            adicionar.Encerrar();
        }
    }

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

        var r = await ExibirAsync(new SimpleContentDialogCreateOptions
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
        await _guarda.WaitAsync();
        try { await servico.ShowAsync(dialogo, CancellationToken.None); }
        finally { _guarda.Release(); }
        return salvo;
    }
}
