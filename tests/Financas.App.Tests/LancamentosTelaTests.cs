using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Financas.App.Infra;
using Financas.App.ViewModels;
using Financas.App.Views;
using Financas.Application;
using Financas.Application.Categorias;
using Financas.Application.Lancamentos;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Appearance;

namespace Financas.App.Tests;

/// <summary>
/// Tela Lançamentos com o view model real sobre um banco SQLite temporário: coluna "Valor total", ordenação pelo
/// cabeçalho (inclusive depois das recargas), menu de contexto e layout da grade.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public class LancamentosTelaTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 1);

    private sealed class Relogio : IRelogio
    {
        public DateOnly Hoje => LancamentosTelaTests.Hoje;
        public DateTime AgoraUtc => Hoje.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
    }

    private sealed class DialogosFalsos : IDialogos
    {
        public bool Confirmar { get; set; } = true;
        public List<string> Confirmacoes { get; } = [];

        public Task<bool> ConfirmarAsync(string titulo, string msg) { Confirmacoes.Add(titulo); return Task.FromResult(Confirmar); }
        public Task MostrarErroAsync(string msg) => throw new InvalidOperationException(msg);
        public Task<EscopoAlteracao?> PerguntarEscopoAsync() => Task.FromResult<EscopoAlteracao?>(null);
        public Task<bool> MostrarFormularioAsync(LancamentoFormularioViewModel formulario) => throw new NotSupportedException();
        public Task<bool> MostrarBaixaAsync(DarBaixaViewModel baixa) => throw new NotSupportedException();
        public Task<DateOnly?> PerguntarDataAsync(string titulo, string msg, DateOnly padrao) => throw new NotSupportedException();
        public Task<bool> MostrarPersonalizarPainelAsync(PersonalizarPainelViewModel painel) => throw new NotSupportedException();
        public Task<bool> MostrarCategoriaAsync(CategoriaFormularioViewModel formulario) => throw new NotSupportedException();
        public Task<bool> MostrarUsuarioAsync(UsuarioFormularioViewModel formulario) => throw new NotSupportedException();
        public Task<bool> MostrarConfigurarFamiliaAsync(ConfigurarFamiliaViewModel formulario) => throw new NotSupportedException();
        public Task<bool> MostrarAdicionarCelularAsync(AdicionarCelularViewModel adicionar) => throw new NotSupportedException();
        public string? EscolherArquivoParaSalvar(string titulo, string nomeSugerido, string filtro) => throw new NotSupportedException();
    }

    private sealed class Ambiente : IAsyncDisposable
    {
        private readonly string _pasta = Path.Combine(Path.GetTempPath(), "financas-teste-" + Guid.NewGuid().ToString("N"));
        private ServiceProvider _sp = null!;
        public DialogosFalsos Dialogos { get; } = new();
        public LancamentoService Lancamentos => _sp.GetRequiredService<LancamentoService>();
        public Guid CategoriaDespesa { get; private set; }

        public static async Task<Ambiente> CriarAsync()
        {
            var a = new Ambiente();
            var caminho = Path.Combine(a._pasta, "financas.db");
            var relogio = new Relogio();
            await new DbInicializador(caminho, PapelBanco.Pc, relogio).InicializarAsync();
            var s = new ServiceCollection();
            s.AddSingleton<IRelogio>(relogio);
            s.AddInfraestrutura(caminho, PapelBanco.Pc);
            s.AddAplicacao();
            a._sp = s.BuildServiceProvider();
            await a._sp.GetRequiredService<UsuarioAtualService>().CarregarAsync();
            a.CategoriaDespesa = (await a._sp.GetRequiredService<CategoriaService>().TodasAsync())
                .First(c => c.Tipo == TipoLancamento.Despesa).Id;
            return a;
        }

        public LancamentosViewModel CriarVm() => new(
            Lancamentos, _sp.GetRequiredService<EdicaoService>(), _sp.GetRequiredService<CategoriaService>(),
            _sp.GetRequiredService<UsuarioService>(), new MesNavegavel(new Relogio()), new Relogio(), Dialogos,
            () => throw new NotSupportedException(), () => throw new NotSupportedException());

        public Task<Guid> CriarAsync(string descricao, decimal valor, TipoRepeticao rep = TipoRepeticao.Unico,
            int dia = 10, int? parcelas = null, int atual = 1) =>
            Lancamentos.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, descricao, valor, CategoriaDespesa,
                new DateOnly(2026, 12, dia), rep, TotalParcelas: parcelas, ParcelaAtual: atual));

        public async ValueTask DisposeAsync()
        {
            await _sp.DisposeAsync();
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(_pasta, recursive: true); } catch (IOException) { }
        }
    }

    // ---- View model ----

    [Fact]
    public async Task Parcelado_tem_valor_total_da_compra_e_os_demais_nao()
    {
        await using var amb = await Ambiente.CriarAsync();
        await amb.CriarAsync("Mercado", 50m);
        await amb.CriarAsync("Aluguel", 900m, TipoRepeticao.FixoMensal);
        await amb.CriarAsync("Notebook", 138.15m, TipoRepeticao.Parcelado, parcelas: 5, atual: 3);
        var vm = amb.CriarVm();
        await vm.CarregarAsync();

        var parcela = vm.Itens.Single(i => i.Descricao == "Notebook");
        Assert.Equal("3/5", parcela.Parcela);
        Assert.Equal(27.63m, parcela.Valor);
        Assert.Equal(138.15m, parcela.ValorTotal);
        Assert.Null(vm.Itens.Single(i => i.Descricao == "Mercado").ValorTotal);
        var fixo = vm.Itens.Single(i => i.Descricao == "Aluguel");
        Assert.True(fixo.TemRecorrencia);
        Assert.Null(fixo.ValorTotal);
    }

    [Fact]
    public async Task Clique_no_cabecalho_ordena_alterna_e_a_ordem_sobrevive_as_recargas()
    {
        await using var amb = await Ambiente.CriarAsync();
        await amb.CriarAsync("banana", 30m, dia: 5);
        await amb.CriarAsync("Ábaco", 10m, dia: 20);
        await amb.CriarAsync("cereja", 20m, dia: 1);
        var vm = amb.CriarVm();
        await vm.CarregarAsync();
        string[] Nomes() => vm.Itens.Select(i => i.Descricao).ToArray();

        Assert.Equal(["cereja", "banana", "Ábaco"], Nomes()); // padrão: vencimento

        vm.OrdenarPor(ColunaLancamento.Descricao);
        Assert.Equal(["Ábaco", "banana", "cereja"], Nomes());
        vm.OrdenarPor(ColunaLancamento.Descricao);
        Assert.True(vm.OrdemDecrescente);
        Assert.Equal(["cereja", "banana", "Ábaco"], Nomes());

        vm.OrdenarPor(ColunaLancamento.Valor); // outra coluna volta a crescente
        Assert.False(vm.OrdemDecrescente);
        Assert.Equal(["Ábaco", "cereja", "banana"], Nomes());

        await amb.CriarAsync("damasco", 15m, dia: 3);
        await vm.CarregarAsync();
        Assert.Equal(["Ábaco", "damasco", "cereja", "banana"], Nomes());
        vm.Busca = "c";
        Assert.Equal(ColunaLancamento.Valor, vm.Ordenacao);
        Assert.Equal(["Ábaco", "damasco", "cereja"], Nomes());
    }

    [Fact]
    public void Ordenacao_por_valor_total_deixa_os_sem_total_no_fim_e_situacao_vai_de_vencido_a_pago()
    {
        static LancamentoItem Item(string d, decimal? total, StatusLancamento status, int dia) => new(
            new Domain.Entidades.Lancamento
            {
                Descricao = d, Valor = 1m, Status = status, DataVencimento = new DateOnly(2026, 12, dia),
                RecorrenciaId = total is null ? null : Guid.NewGuid(), NumeroParcela = total is null ? null : 1,
            }, Hoje, valorTotalCompra: total);

        var itens = new List<LancamentoItem>
        {
            Item("sem", null, StatusLancamento.Pendente, 5),
            Item("cem", 100m, StatusLancamento.Pago, 10),
            Item("dez", 10m, StatusLancamento.Pendente, 1),
            new(new Domain.Entidades.Lancamento { Descricao = "atrasado", Valor = 1m, DataVencimento = new DateOnly(2026, 11, 20) }, Hoje),
        };

        string[] Por(ColunaLancamento c, bool desc) =>
            OrdenacaoLancamentos.Ordenar(itens, c, desc).Select(i => i.Descricao).ToArray();

        Assert.Equal(["dez", "cem", "sem", "atrasado"], Por(ColunaLancamento.ValorTotal, false));
        Assert.Equal(["cem", "dez", "sem", "atrasado"], Por(ColunaLancamento.ValorTotal, true));
        Assert.Equal(["atrasado", "dez", "sem", "cem"], Por(ColunaLancamento.Situacao, false));
        Assert.Equal(["cem", "sem", "dez", "atrasado"], Por(ColunaLancamento.Situacao, true));
        Assert.Equal(["sem", "cem", "dez", "atrasado"], OrdenacaoLancamentos.Ordenar(itens, null, false).Select(i => i.Descricao));
    }

    [Fact]
    public async Task Comandos_da_linha_so_ficam_disponiveis_quando_fazem_sentido()
    {
        await using var amb = await Ambiente.CriarAsync();
        var id = await amb.CriarAsync("Luz", 120m);
        await amb.CriarAsync("Aluguel", 900m, TipoRepeticao.FixoMensal);
        await amb.Lancamentos.DarBaixaAsync(id, Hoje, 120m);
        var vm = amb.CriarVm();
        await vm.CarregarAsync();
        var pago = vm.Itens.Single(i => i.Descricao == "Luz");
        var fixo = vm.Itens.First(i => i.Descricao == "Aluguel");

        Assert.False(vm.DarBaixaCommand.CanExecute(pago));
        Assert.True(vm.EstornarCommand.CanExecute(pago));
        Assert.True(vm.DarBaixaCommand.CanExecute(fixo));
        Assert.False(vm.EstornarCommand.CanExecute(fixo));
        Assert.True(vm.EncerrarRepeticaoCommand.CanExecute(fixo));
        Assert.False(vm.EncerrarRepeticaoCommand.CanExecute(pago));
        Assert.True(vm.EditarCommand.CanExecute(pago));
        Assert.True(vm.ExcluirCommand.CanExecute(pago));
        Assert.False(vm.EditarCommand.CanExecute(null));
        Assert.Equal("Marcar como pago", fixo.RotuloMarcarPago);
        Assert.Equal("Desfazer pagamento", pago.RotuloDesfazer);
    }

    // ---- Tela (STA) ----

    /// <summary>A página precisa dos estilos do WPF-UI na Application (ver <see cref="TelaWpf"/>).</summary>
    private static void EmSta(Func<Task> acao) => TelaWpf.EmSta(acao, recursosWpfUi: true);

    private static async Task EsperarAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 300 && !condicao(); i++)
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Task.Delay(1);
        Assert.True(condicao(), "a tela não chegou ao estado esperado");
    }

    private static IEnumerable<DependencyObject> Descendentes(DependencyObject raiz)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            yield return filho;
            foreach (var d in Descendentes(filho)) yield return d;
        }
    }

    private static (Window janela, LancamentosPage pagina, DataGrid grade) Hospedar(LancamentosViewModel vm, double largura)
    {
        var pagina = new LancamentosPage(vm);
        var janela = new Window
        {
            Width = largura, Height = 600, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            // O mesmo Frame que mostra as páginas dentro do NavigationView do aplicativo.
            Content = new Wpf.Ui.Controls.NavigationViewContentPresenter { Content = pagina },
        };
        // Fundo e texto do tema, como na FluentWindow do aplicativo (uma Window comum é branca com texto preto).
        janela.SetResourceReference(Control.BackgroundProperty, "ApplicationBackgroundBrush");
        janela.SetResourceReference(Control.ForegroundProperty, "TextFillColorPrimaryBrush");
        janela.Show();
        return (janela, pagina, (DataGrid)pagina.FindName("Grade"));
    }

    private static Rect Limites(FrameworkElement e, Visual relativoA) =>
        e.TransformToAncestor(relativoA).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));

    [Fact]
    public void Tela_alinha_valores_a_direita_mostra_o_total_e_o_menu_desfaz_o_pagamento() => EmSta(async () =>
    {
        await using var amb = await Ambiente.CriarAsync();
        var luz = await amb.CriarAsync("Luz", 120m);
        await amb.CriarAsync("Notebook", 138.15m, TipoRepeticao.Parcelado, parcelas: 5, atual: 3);
        await amb.Lancamentos.DarBaixaAsync(luz, Hoje, 120m);
        var vm = amb.CriarVm();
        var (janela, _, grade) = Hospedar(vm, 1300);
        try
        {
            await EsperarAsync(() => vm.Itens.Count == 2 && Descendentes(grade).OfType<DataGridRow>().Count() == 2);

            // Cabeçalho "Valor" e o valor da célula terminam na mesma borda direita (com folga para a próxima coluna).
            var colValor = grade.Columns.Single(c => (string)c.Header == "Valor");
            var cabecalho = Descendentes(grade).OfType<System.Windows.Controls.Primitives.DataGridColumnHeader>()
                .Single(h => h.Column == colValor);
            var textoCabecalho = Descendentes(cabecalho).OfType<TextBlock>().First(t => t.Text == "Valor");

            // O cabeçalho à direita tem o mesmo visual das outras colunas (não o padrão do WPF, que parece botão).
            var cabecalhoVencimento = Descendentes(grade).OfType<System.Windows.Controls.Primitives.DataGridColumnHeader>()
                .Single(h => h.Column is not null && (string)h.Column.Header == "Vencimento");
            var textoVencimento = Descendentes(cabecalhoVencimento).OfType<TextBlock>().First(t => t.Text == "Vencimento");
            Assert.Same(cabecalhoVencimento.Template, cabecalho.Template);
            Assert.Equal(cabecalhoVencimento.Background, cabecalho.Background);
            Assert.Equal(textoVencimento.FontWeight, textoCabecalho.FontWeight);
            Assert.Equal(textoVencimento.FontSize, textoCabecalho.FontSize);
            // Depois de cada recarga as linhas são recriadas: espera a do Notebook estar desenhada.
            DataGridRow? Linha(string descricao) => Descendentes(grade).OfType<DataGridRow>()
                .SingleOrDefault(r => r.Item is LancamentoItem i && i.Descricao == descricao && r.IsLoaded);
            TextBlock? Texto(DataGridRow? r, string texto) => r is null ? null
                : Descendentes(r).OfType<TextBlock>().SingleOrDefault(t => t.Text == texto && t.ActualWidth > 0);
            await EsperarAsync(() => Texto(Linha("Notebook"), "R$ 27,63") is not null);
            var linha = Linha("Notebook")!;
            var textoValor = Texto(linha, "R$ 27,63")!;
            // TextAlignment=Right: o texto da célula termina na borda direita do TextBlock (antes da margem).
            void ConferirAlinhamento(string quando)
            {
                var direitaCelula = Limites(textoValor, grade).Right;
                var direitaCabecalho = Limites(textoCabecalho, grade).Right;
                var direitaColuna = Limites(cabecalho, grade).Right;
                var medidas = $"{quando}: cabeçalho {direitaCabecalho}, célula {direitaCelula}, coluna {direitaColuna}";
                Assert.True(Math.Abs(direitaCabecalho - direitaCelula) <= 6, "cabeçalho e valor desalinhados " + medidas);
                Assert.True(direitaColuna - direitaCelula is >= 12 and <= 30, "valor sem folga para a próxima coluna " + medidas);
            }
            ConferirAlinhamento("sem ordenação");
            // Com a seta de ordenação no cabeçalho, o texto continua alinhado com os valores.
            vm.OrdenarPor(ColunaLancamento.Valor);
            await EsperarAsync(() => colValor.SortDirection == ListSortDirection.Ascending);
            await EsperarAsync(() => Texto(Linha("Notebook"), "R$ 27,63") is not null);
            linha = Linha("Notebook")!;
            textoValor = Texto(linha, "R$ 27,63")!;
            ConferirAlinhamento("crescente");
            vm.OrdenarPor(ColunaLancamento.Valor);
            await EsperarAsync(() => colValor.SortDirection == ListSortDirection.Descending);
            await EsperarAsync(() => Texto(Linha("Notebook"), "R$ 27,63") is not null);
            linha = Linha("Notebook")!;
            textoValor = Texto(linha, "R$ 27,63")!;
            ConferirAlinhamento("decrescente");

            Assert.Contains(Descendentes(linha).OfType<TextBlock>(), t => t.Text == "R$ 138,15");

            // Menu de contexto da linha paga: "Desfazer pagamento" visível, "Marcar como pago" escondido.
            await EsperarAsync(() => Linha("Luz") is not null);
            var linhaPaga = Linha("Luz")!;
            // O botão direito seleciona a linha do menu.
            grade.SelectedItem = linha.Item;
            var cliqueDireito = new System.Windows.Input.MouseButtonEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Right)
                { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseDownEvent }; // o WPF o traduz em PreviewMouseRightButtonDown em cada elemento
            Descendentes(linhaPaga).OfType<TextBlock>().First().RaiseEvent(cliqueDireito);
            Assert.Same(linhaPaga.Item, grade.SelectedItem);

            var menu = linhaPaga.ContextMenu;
            Assert.NotNull(menu);
            menu.PlacementTarget = linhaPaga;
            menu.IsOpen = true;
            await EsperarAsync(() => menu.Items.OfType<MenuItem>().First().Command is not null);
            var itens = menu.Items.OfType<MenuItem>().ToList();
            Assert.Equal(Visibility.Collapsed, itens.Single(m => (string)m.Header == "Marcar como pago").Visibility);
            var desfazer = itens.Single(m => (string)m.Header == "Desfazer pagamento");
            Assert.Equal(Visibility.Visible, desfazer.Visibility);
            Assert.Contains(itens, m => (string)m.Header == "Editar" && m.Command == vm.EditarCommand);
            Assert.Contains(itens, m => (string)m.Header == "Excluir" && m.Command == vm.ExcluirCommand);
            Assert.True(desfazer.IsEnabled);
            menu.IsOpen = false;

            desfazer.Command.Execute(desfazer.CommandParameter);
            await EsperarAsync(() => vm.Itens.Single(i => i.Descricao == "Luz").Pago == false);
            Assert.Equal(["Estornar baixa"], amb.Dialogos.Confirmacoes); // mesma confirmação do botão
        }
        finally { janela.Close(); }
    });

    [Fact]
    public void Seta_de_ordenacao_continua_no_cabecalho_depois_de_recarregar() => EmSta(async () =>
    {
        await using var amb = await Ambiente.CriarAsync();
        await amb.CriarAsync("b", 1m, dia: 1);
        await amb.CriarAsync("a", 2m, dia: 2);
        var vm = amb.CriarVm();
        var (janela, _, grade) = Hospedar(vm, 1300);
        try
        {
            await EsperarAsync(() => vm.Itens.Count == 2);
            var colDescricao = grade.Columns.Single(c => c.SortMemberPath == "Descricao");
            var args = new DataGridSortingEventArgs(colDescricao);
            grade.GetType().GetMethod("OnSorting", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(grade, [args]);
            Assert.Equal(ListSortDirection.Ascending, colDescricao.SortDirection);
            Assert.Equal("a", vm.Itens[0].Descricao);

            await vm.CarregarAsync();
            await EsperarAsync(() => true);
            Assert.Equal(ListSortDirection.Ascending, colDescricao.SortDirection);
            Assert.Equal(["a", "b"], vm.Itens.Select(i => i.Descricao));
            Assert.Empty(grade.Items.SortDescriptions);
            Assert.All(grade.Columns.Where(c => c != colDescricao), c => Assert.Null(c.SortDirection));
            Assert.False(grade.Columns.Single(c => (string)c.Header == "Ações").CanUserSort);
        }
        finally { janela.Close(); }
    });

    [Fact]
    public void Valor_total_so_aparece_quando_ha_parcela_visivel() => EmSta(async () =>
    {
        await using var amb = await Ambiente.CriarAsync();
        await amb.CriarAsync("Mercado", 50m);
        await amb.CriarAsync("Notebook", 100m, TipoRepeticao.Parcelado, parcelas: 2);
        var vm = amb.CriarVm();
        var (janela, _, grade) = Hospedar(vm, 1300);
        try
        {
            var coluna = grade.Columns.Single(c => (string)c.Header == "Valor total");
            await EsperarAsync(() => vm.Itens.Count == 2);
            Assert.Equal(Visibility.Visible, coluna.Visibility);
            vm.Busca = "Mercado";
            Assert.False(vm.TemParcelado);
            Assert.Equal(Visibility.Collapsed, coluna.Visibility);
            vm.Busca = "";
            Assert.Equal(Visibility.Visible, coluna.Visibility);
        }
        finally { janela.Close(); }
    });

    /// <summary>
    /// No tema escuro as linhas ficavam brancas com o texto claro do tema (invisível): o RowStyle era baseado no estilo
    /// padrão do WPF para DataGridRow (fundo SystemColors.Window), não no do WPF-UI. Confere o fundo efetivo das linhas e
    /// o contraste dos textos, ícones, rodapé e menu do botão direito nos dois temas, com e sem seleção.
    /// </summary>
    [Theory]
    [InlineData(ApplicationTheme.Light)]
    [InlineData(ApplicationTheme.Dark)]
    public void Grade_rodape_e_menu_seguem_o_tema(ApplicationTheme tema) => TelaWpf.EmSta(async () =>
    {
        await using var amb = await Ambiente.CriarAsync();
        var luz = await amb.CriarAsync("Luz", 120m);
        await amb.CriarAsync("Notebook", 138.15m, TipoRepeticao.Parcelado, parcelas: 5, atual: 3);
        await amb.Lancamentos.DarBaixaAsync(luz, Hoje, 120m);
        var vm = amb.CriarVm();
        var (janela, pagina, grade) = Hospedar(vm, 1300);
        try
        {
            DataGridRow? Linha(string descricao) => Descendentes(grade).OfType<DataGridRow>()
                .SingleOrDefault(r => r.Item is LancamentoItem i && i.Descricao == descricao && r.IsLoaded);
            TextBlock? Texto(DependencyObject? raiz, string texto) => raiz is null ? null
                : Descendentes(raiz).OfType<TextBlock>().FirstOrDefault(t => t.Text == texto && t.ActualWidth > 0);
            await EsperarAsync(() => Texto(Linha("Notebook"), "Notebook") is not null && Texto(Linha("Luz"), "Luz") is not null);
            var escuro = tema == ApplicationTheme.Dark;

            void ConferirLinha(string descricao, string quando)
            {
                var linha = Linha(descricao)!;
                var item = (LancamentoItem)linha.Item;
                var fundo = CoresTela.FundoEfetivo(Texto(linha, descricao)!);
                Assert.True(escuro == CoresTela.Luminancia(fundo) < 0.2,
                    $"{quando}: fundo da linha {descricao} {fundo} não combina com o tema {tema}");
                foreach (var t in new[] { item.VencimentoTexto, item.Descricao, item.UsuarioNome, item.Situacao })
                    CoresTela.AssertLegivel(Texto(linha, t)!, $"{quando}, {descricao}: \"{t}\"");
                foreach (var icone in Descendentes(linha).OfType<Wpf.Ui.Controls.SymbolIcon>()
                             .Where(i => i.Symbol is Wpf.Ui.Controls.SymbolRegular.Edit24 or Wpf.Ui.Controls.SymbolRegular.Delete24))
                    CoresTela.AssertLegivel(icone, $"{quando}, {descricao}: ícone {icone.Symbol}", minimo: 3);
            }

            ConferirLinha("Notebook", "sem seleção");
            ConferirLinha("Luz", "sem seleção");
            grade.SelectedItem = Linha("Notebook")!.Item;
            await EsperarAsync(() => Linha("Notebook")?.IsSelected == true);
            ConferirLinha("Notebook", "selecionada");

            // Rodapé de totais.
            var rodape = Descendentes(pagina).OfType<TextBlock>().First(t => t.Text.StartsWith("Saldo: "));
            CoresTela.AssertLegivel(rodape, "rodapé");

            // Menu do botão direito.
            var linhaLuz = Linha("Luz")!;
            var menu = linhaLuz.ContextMenu!;
            menu.PlacementTarget = linhaLuz;
            menu.IsOpen = true;
            try
            {
                await EsperarAsync(() => Texto(menu, "Editar") is not null);
                CoresTela.AssertLegivel(Texto(menu, "Editar")!, "menu: Editar");
                var fundoMenu = CoresTela.FundoEfetivo(Texto(menu, "Editar")!);
                Assert.True(escuro == CoresTela.Luminancia(fundoMenu) < 0.2, $"fundo do menu {fundoMenu} não combina com o tema {tema}");
            }
            finally { menu.IsOpen = false; }
        }
        finally { janela.Close(); }
    }, recursosWpfUi: true, tema);

    [Theory]
    [InlineData(1300, true, true)]
    [InlineData(920, true, false)]
    [InlineData(780, false, false)]
    public void Em_janela_estreita_as_acoes_continuam_visiveis(double largura, bool categoria, bool por) => EmSta(async () =>
    {
        await using var amb = await Ambiente.CriarAsync();
        await amb.CriarAsync("Uma descrição bem comprida para ocupar espaço na coluna", 10m);
        await amb.CriarAsync("Notebook", 100m, TipoRepeticao.Parcelado, parcelas: 2);
        var vm = amb.CriarVm();
        var (janela, _, grade) = Hospedar(vm, largura);
        try
        {
            await EsperarAsync(() => Descendentes(grade).OfType<DataGridRow>().Count() == 2);
            Assert.Equal(Visibility.Visible, grade.Columns.Single(c => (string)c.Header == "Valor total").Visibility);
            var acoes = grade.Columns.Single(c => (string)c.Header == "Ações");
            var cabecalho = Descendentes(grade).OfType<System.Windows.Controls.Primitives.DataGridColumnHeader>()
                .Single(h => h.Column == acoes);
            Assert.True(Limites(cabecalho, grade).Right <= grade.ActualWidth + 0.5,
                $"Ações termina em {Limites(cabecalho, grade).Right}, a grade tem {grade.ActualWidth}");
            Assert.Equal(categoria, grade.Columns.Single(c => (string)c.Header == "Categoria").Visibility == Visibility.Visible);
            Assert.Equal(por, grade.Columns.Single(c => (string)c.Header == "Por").Visibility == Visibility.Visible);
        }
        finally { janela.Close(); }
    });
}
