using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.Application;
using Financas.Application.Lancamentos;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;
using Financas.Mobile.Infra;
using Financas.Mobile.Views;

namespace Financas.Mobile.ViewModels;

/// <summary>
/// Aba Lançamentos: lista do mês com filtros, (+) e as ações ao tocar no item. As regras (filtros, textos, ações,
/// escopo, somente leitura) ficam em <see cref="LancamentosCelular"/> (testadas em Financas.Application.Tests); o
/// trabalho no banco roda fora da thread da UI e nenhum comando deixa escapar exceção.
/// </summary>
public partial class LancamentosViewModel : ObservableObject
{
    private readonly ConsultaLancamentosCelular _consulta;
    private readonly LancamentoService _lancamentos;
    private readonly EdicaoService _edicao;
    private readonly SincronizacaoViewModel _status;
    private readonly INavegacao _navegacao;
    private readonly IDialogos _dialogos;
    private readonly Func<LancamentoFormularioViewModel> _novoFormulario;
    private readonly Func<DarBaixaViewModel> _novaBaixa;

    private int _versaoCarga;
    /// <summary>null até a primeira carga: não mostra a dica "Sincronize…" antes de saber.</summary>
    private bool? _usuarioPresente;
    private bool _ocupado;

    public LancamentosViewModel(
        ConsultaLancamentosCelular consulta, LancamentoService lancamentos, EdicaoService edicao, SincronizacaoViewModel status,
        IRelogio relogio, INavegacao navegacao, IDialogos dialogos,
        Func<LancamentoFormularioViewModel> novoFormulario, Func<DarBaixaViewModel> novaBaixa)
    {
        (_consulta, _lancamentos, _edicao, _status, _navegacao, _dialogos, _novoFormulario, _novaBaixa) =
            (consulta, lancamentos, edicao, status, navegacao, dialogos, novoFormulario, novaBaixa);
        Ano = relogio.Hoje.Year;
        Mes = relogio.Hoje.Month;
        TituloMes = LancamentosCelular.TituloMes(Ano, Mes);
        TextoVazio = LancamentosCelular.TextoVazio(Filtro);
        foreach (var (f, texto) in LancamentosCelular.Filtros)
            Filtros.Add(new OpcaoFiltro(f, texto, FiltrarCommand) { Selecionado = f == Filtro });
        AplicarPermissoes();

        // Depois de cada sincronização (o aviso pode chegar fora da thread da UI) e quando o vínculo é revogado.
        _status.Sincronizou += (_, _) => Observar(_navegacao.NaUiAsync(() => _ = CarregarAsync()), "Lancamentos.Sincronizou");
        _status.PropertyChanged += AoMudarStatus;
    }

    public ObservableCollection<LancamentoItem> Itens { get; } = [];
    public ObservableCollection<OpcaoFiltro> Filtros { get; } = [];

    public int Ano { get; private set; }
    public int Mes { get; private set; }
    public FiltroLancamentos Filtro { get; private set; } = FiltroLancamentos.Todos;

    [ObservableProperty] public partial string TituloMes { get; set; } = "";
    [ObservableProperty] public partial bool MesHabilitado { get; set; } = true;
    [ObservableProperty] public partial string? AvisoFiltro { get; set; }
    [ObservableProperty] public partial bool TemAvisoFiltro { get; set; }
    [ObservableProperty] public partial string TextoVazio { get; set; } = "";
    [ObservableProperty] public partial bool Vazio { get; set; }
    [ObservableProperty] public partial bool Carregando { get; set; }

    /// <summary>Mensagem da última ação (ex.: pagos mantidos na exclusão em lote) ou de erro ao carregar.</summary>
    [ObservableProperty] public partial string? Aviso { get; set; }
    [ObservableProperty] public partial bool TemAviso { get; set; }

    /// <summary>Por que não dá para lançar/alterar agora (somente leitura ou sem o usuário no banco).</summary>
    [ObservableProperty] public partial string? Dica { get; set; }
    [ObservableProperty] public partial bool TemDica { get; set; }
    [ObservableProperty] public partial bool PodeLancar { get; set; }

    partial void OnAvisoChanged(string? value) => TemAviso = !string.IsNullOrEmpty(value);
    partial void OnDicaChanged(string? value) => TemDica = !string.IsNullOrEmpty(value);

    private PermissoesLancamentos Permissoes => PermissoesLancamentos.Calcular(_status.SomenteLeitura, _usuarioPresente ?? false);

    private void AplicarPermissoes()
    {
        var p = Permissoes;
        PodeLancar = p.PodeLancar;
        Dica = _usuarioPresente is null && !_status.SomenteLeitura ? null : p.Dica;
    }

    private void AoMudarStatus(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SincronizacaoViewModel.SomenteLeitura)) return;
        try { AplicarPermissoes(); } // SomenteLeitura só muda na thread da UI (SincronizacaoViewModel usa NaUiAsync)
        catch (Exception ex) { Registro.Erro(ex, "Lancamentos.Status"); }
    }

    private static void Observar(Task tarefa, string onde) =>
        tarefa.ContinueWith(t => Registro.Erro(t.Exception!, onde), CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    /// <summary>
    /// Recarrega a lista (mês ou filtro de qualquer mês). Nunca lança. Cargas antigas que terminam depois são descartadas.
    /// Chamado na thread da UI; a consulta roda em outra thread.
    /// </summary>
    public async Task CarregarAsync()
    {
        var versao = ++_versaoCarga;
        var (ano, mes, filtro) = (Ano, Mes, Filtro);
        Carregando = true;
        try
        {
            var lista = await Task.Run(() => _consulta.CarregarAsync(ano, mes, filtro));
            if (versao != _versaoCarga) return;

            Itens.Clear();
            foreach (var i in lista.Itens) Itens.Add(new LancamentoItem(i, AbrirItemCommand));
            Vazio = Itens.Count == 0;
            _usuarioPresente = lista.UsuarioPresente;
            AplicarPermissoes();
            if (Aviso == SincronizadorCelular.MensagemErroInesperado) Aviso = null;
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Lancamentos.Carregar");
            if (versao == _versaoCarga) Aviso = SincronizadorCelular.MensagemErroInesperado;
        }
        finally
        {
            if (versao == _versaoCarga) Carregando = false;
        }
    }

    [RelayCommand]
    private Task MesAnteriorAsync() => DeslocarMesAsync(-1);

    [RelayCommand]
    private Task ProximoMesAsync() => DeslocarMesAsync(1);

    private async Task DeslocarMesAsync(int meses)
    {
        try
        {
            if (LancamentosCelular.IgnoraMes(Filtro)) return;
            var d = new DateOnly(Ano, Mes, 1).AddMonths(meses);
            (Ano, Mes) = (d.Year, d.Month);
            TituloMes = LancamentosCelular.TituloMes(Ano, Mes);
            Aviso = null;
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Lancamentos.Mes");
        }
        await CarregarAsync();
    }

    [RelayCommand]
    private async Task FiltrarAsync(OpcaoFiltro? opcao)
    {
        try
        {
            if (opcao is null) return;
            Filtro = opcao.Filtro;
            foreach (var f in Filtros) f.Selecionado = f.Filtro == Filtro;
            MesHabilitado = !LancamentosCelular.IgnoraMes(Filtro);
            AvisoFiltro = LancamentosCelular.AvisoFiltro(Filtro);
            TemAvisoFiltro = AvisoFiltro is not null;
            TextoVazio = LancamentosCelular.TextoVazio(Filtro);
            Aviso = null;
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Lancamentos.Filtrar");
        }
        await CarregarAsync();
    }

    /// <summary>Usado pelos alertas do Início (Vencidos / A vencer) antes de trocar para esta aba. Nunca lança.</summary>
    public Task AplicarFiltroAsync(FiltroLancamentos filtro) =>
        FiltrarAsync(Filtros.FirstOrDefault(f => f.Filtro == filtro));

    // ---- Ações ----

    [RelayCommand]
    private Task NovoAsync() => ExecutarAsync("Lancamentos.Novo", async () =>
    {
        if (_usuarioPresente is null && !_status.SomenteLeitura) await CarregarAsync();
        if (!Permissoes.PodeLancar)
        {
            await _dialogos.AvisarAsync("Novo lançamento", Permissoes.Dica ?? SincronizadorCelular.MensagemErroInesperado);
            return;
        }
        var form = _novoFormulario();
        await form.PrepararNovoAsync();
        await AbrirFormularioAsync(form);
    });

    [RelayCommand]
    private Task AbrirItemAsync(LancamentoItem? item) => ExecutarAsync("Lancamentos.Item", async () =>
    {
        if (item is null) return;
        var permissoes = Permissoes;
        var acoes = LancamentosCelular.Acoes(item.Dados, permissoes);
        if (acoes.Count == 0)
        {
            await _dialogos.AvisarAsync(item.Descricao, permissoes.Dica ?? PermissoesLancamentos.DicaSomenteLeitura);
            return;
        }

        var escolha = await _dialogos.EscolherAsync(item.Descricao, acoes.Select(a => a.Texto).ToList());
        switch (LancamentosCelular.LerAcao(acoes, escolha))
        {
            case AcaoLancamento.DarBaixa: await DarBaixaAsync(item); break;
            case AcaoLancamento.Estornar: await EstornarAsync(item); break;
            case AcaoLancamento.Editar: await EditarAsync(item); break;
            case AcaoLancamento.Excluir: await ExcluirAsync(item); break;
        }
    });

    private async Task DarBaixaAsync(LancamentoItem item)
    {
        var baixa = _novaBaixa();
        baixa.Preparar(item.Dados);
        baixa.Concluido += (_, salvo) => { if (salvo) _ = CarregarAsync(); };
        await _navegacao.AbrirAsync(() => new DarBaixaPage(baixa));
    }

    private async Task EstornarAsync(LancamentoItem item)
    {
        if (!await _dialogos.ConfirmarAsync("Estornar baixa", $"Voltar \"{item.Descricao}\" para pendente?", "Estornar", "Cancelar"))
            return;
        await Task.Run(() => _lancamentos.EstornarAsync(item.Dados.Id));
        await CarregarAsync();
    }

    private async Task EditarAsync(LancamentoItem item)
    {
        var escopo = await EscopoAsync(item, AcaoLancamento.Editar);
        if (escopo is null) return;
        var form = _novoFormulario();
        await form.PrepararEdicaoAsync(item.Dados.Entidade, escopo.Value);
        await AbrirFormularioAsync(form);
    }

    private async Task ExcluirAsync(LancamentoItem item)
    {
        EscopoAlteracao escopo;
        if (LancamentosCelular.PerguntaEscopo(item.Dados, AcaoLancamento.Excluir))
        {
            if (await EscopoAsync(item, AcaoLancamento.Excluir) is not { } e) return;
            escopo = e;
        }
        else
        {
            if (!await _dialogos.ConfirmarAsync("Excluir lançamento", $"Excluir \"{item.Descricao}\"?", "Excluir", "Cancelar")) return;
            escopo = EscopoAlteracao.SoEste;
        }

        await Task.Run(() => _edicao.ExcluirAsync(item.Dados.Id, escopo));
        await CarregarAsync();
        Aviso = LancamentosCelular.AvisoAposExcluir(item.Dados, escopo);
    }

    /// <summary>Itens que se repetem perguntam Só este / Este e próximos / Todos; os demais são "Só este".</summary>
    private async Task<EscopoAlteracao?> EscopoAsync(LancamentoItem item, AcaoLancamento acao)
    {
        if (!LancamentosCelular.PerguntaEscopo(item.Dados, acao)) return EscopoAlteracao.SoEste;
        var escolha = await _dialogos.EscolherAsync(
            $"{LancamentosCelular.TituloEscopo}\n{LancamentosCelular.MensagemEscopo(acao)}", LancamentosCelular.OpcoesEscopo);
        return LancamentosCelular.LerEscopo(escolha);
    }

    private async Task AbrirFormularioAsync(LancamentoFormularioViewModel form)
    {
        form.Concluido += (_, salvo) => { if (salvo) _ = CarregarAsync(); };
        await _navegacao.AbrirFolhaAsync(() => new LancamentoFormularioPage(form));
    }

    /// <summary>
    /// Uma ação por vez. Regra de negócio vira aviso com a mensagem do serviço (e a lista é recarregada, pois o
    /// estado pode ter mudado); qualquer outra exceção vai para o log e mostra a mensagem genérica.
    /// </summary>
    private async Task ExecutarAsync(string onde, Func<Task> acao)
    {
        if (_ocupado) return;
        _ocupado = true;
        Aviso = null;
        try
        {
            await acao();
        }
        catch (RegraNegocioException ex)
        {
            await AvisarSemFalharAsync("Não foi possível", ex.Message, onde);
            await CarregarAsync();
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, onde);
            await AvisarSemFalharAsync("Erro", SincronizadorCelular.MensagemErroInesperado, onde);
            await CarregarAsync();
        }
        finally
        {
            _ocupado = false;
        }
    }

    private async Task AvisarSemFalharAsync(string titulo, string mensagem, string onde)
    {
        try { await _dialogos.AvisarAsync(titulo, mensagem); }
        catch (Exception ex) { Registro.Erro(ex, onde + ".Aviso"); }
    }
}
