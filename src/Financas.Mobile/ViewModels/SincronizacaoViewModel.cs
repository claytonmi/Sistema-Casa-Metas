using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.Application.Sincronizacao;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;
using Financas.Mobile.Infra;

namespace Financas.Mobile.ViewModels;

/// <summary>Código de versão (versionCode) deste app, para comparar com o APK oferecido pelo PC.</summary>
public sealed record VersaoApp(int Codigo);

/// <summary>
/// Barra de status do topo e o botão ⟳ (o texto vem de <see cref="BarraStatus.Montar"/>). Única instância no app:
/// as telas de lançamento (Tarefas 12/13) leem <see cref="SomenteLeitura"/> e recarregam em <see cref="Sincronizou"/>.
/// </summary>
public partial class SincronizacaoViewModel : ObservableObject
{
    private readonly SincronizadorCelular _sincronizador;
    private readonly ServicoSincronizacaoCelular _servico;
    private readonly IRelogio _relogio;
    private readonly INavegacao _navegacao;
    private readonly VersaoApp _versao;
    private ResultadoCelular? _ultimo;
    private Uri? _download;
    private AcaoBarra _acao;

    public SincronizacaoViewModel(
        SincronizadorCelular sincronizador, ServicoSincronizacaoCelular servico, IRelogio relogio, INavegacao navegacao, VersaoApp versao)
    {
        (_sincronizador, _servico, _relogio, _navegacao, _versao) = (sincronizador, servico, relogio, navegacao, versao);
        _sincronizador.SincronizandoMudou += (_, ativo) =>
        {
            // Chega de uma thread de trabalho: tudo o que mexe na tela passa pela Navegacao (thread da UI).
            Observar(_navegacao.AtualizarSincronizandoAsync(ativo), "Sincronizando"); // chamado já, na ordem dos avisos
            Observar(_navegacao.NaUiAsync(() => Sincronizando = _sincronizador.Sincronizando), "Sincronizando.UI");
        };
    }

    private static void Observar(Task tarefa, string onde) =>
        tarefa.ContinueWith(t => Registro.Erro(t.Exception!, onde), CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    /// <summary>Depois de cada sincronização (com ou sem sucesso): as telas recarregam os dados.</summary>
    public event EventHandler? Sincronizou;

    [ObservableProperty] public partial string Texto { get; set; } = "";
    [ObservableProperty] public partial string? Detalhe { get; set; }
    [ObservableProperty] public partial bool TemDetalhe { get; set; }
    [ObservableProperty] public partial string? TextoAcao { get; set; }
    [ObservableProperty] public partial bool TemAcao { get; set; }
    [ObservableProperty] public partial bool SomenteLeitura { get; set; } = true;
    [ObservableProperty] public partial bool Sincronizando { get; set; }

    /// <summary>Nunca lança: chamado pelo ⟳, ao abrir e ao voltar para o app.</summary>
    [RelayCommand]
    public async Task SincronizarAsync()
    {
        ResultadoCelular r;
        try
        {
            r = await _sincronizador.SincronizarAsync(); // não lança; o trabalho roda fora da thread da UI
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Sincronizar");
            r = new ResultadoCelular(new ResultadoSync(false, null, false, null, null, SincronizadorCelular.MensagemErroInesperado), null);
        }
        await RegistrarAsync(r);
    }

    /// <summary>Guarda o resultado (inclusive o da primeira sincronização após vincular) e refaz a barra. Nunca lança.</summary>
    public async Task RegistrarAsync(ResultadoCelular resultado)
    {
        _ultimo = resultado;
        await AtualizarAsync();
        try
        {
            Sincronizou?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Sincronizou");
        }
    }

    /// <summary>Refaz a barra a partir do banco (fora da thread da UI). Nunca lança.</summary>
    public async Task AtualizarAsync()
    {
        BarraStatus barra;
        try
        {
            barra = await Task.Run(async () =>
            {
                var estado = await _servico.ObterEstadoAsync();
                var pendentes = estado.Revogado ? await _servico.PendentesAsync() : 0;
                return BarraStatus.Montar(estado, _ultimo, pendentes, _versao.Codigo, _relogio.AgoraUtc, TimeZoneInfo.Local);
            });
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "BarraStatus");
            barra = new BarraStatus(SincronizadorCelular.MensagemErroInesperado, null, AcaoBarra.Nenhuma, null, SomenteLeitura);
        }

        try
        {
            await _navegacao.NaUiAsync(() =>
            {
                Texto = barra.Texto;
                Detalhe = barra.Detalhe;
                TemDetalhe = barra.Detalhe is not null;
                _acao = barra.Acao;
                _download = barra.Download;
                TextoAcao = barra.Acao switch { AcaoBarra.VincularDeNovo => "Vincular de novo", AcaoBarra.Baixar => "Baixar", _ => null };
                TemAcao = TextoAcao is not null;
                SomenteLeitura = barra.SomenteLeitura;
            });
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "BarraStatus.UI");
        }
    }

    /// <summary>Nunca lança (ex.: nenhum navegador instalado).</summary>
    [RelayCommand]
    private async Task AcaoAsync()
    {
        try
        {
            switch (_acao)
            {
                case AcaoBarra.VincularDeNovo:
                    await _navegacao.MostrarVincularAsync();
                    break;
                case AcaoBarra.Baixar when _download is { } url:
                    await _navegacao.AbrirNoNavegadorAsync(url);
                    break;
            }
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "BarraStatus.Acao");
            await _navegacao.NaUiAsync(() =>
            {
                Detalhe = _acao == AcaoBarra.Baixar
                    ? "Não foi possível abrir o navegador para baixar a nova versão."
                    : SincronizadorCelular.MensagemErroInesperado;
                TemDetalhe = true;
            });
        }
    }
}
