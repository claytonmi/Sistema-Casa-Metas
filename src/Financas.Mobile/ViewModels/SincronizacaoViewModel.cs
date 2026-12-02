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
            _ = _navegacao.AtualizarSincronizandoAsync(ativo); // chamado já, na ordem dos avisos
            _ = _navegacao.NaUiAsync(() => Sincronizando = _sincronizador.Sincronizando); // sempre o estado mais recente
        };
    }

    /// <summary>Depois de cada sincronização (com ou sem sucesso): as telas recarregam os dados.</summary>
    public event EventHandler? Sincronizou;

    [ObservableProperty] public partial string Texto { get; set; } = "";
    [ObservableProperty] public partial string? Detalhe { get; set; }
    [ObservableProperty] public partial bool TemDetalhe { get; set; }
    [ObservableProperty] public partial string? TextoAcao { get; set; }
    [ObservableProperty] public partial bool TemAcao { get; set; }
    [ObservableProperty] public partial bool SomenteLeitura { get; set; } = true;
    [ObservableProperty] public partial bool Sincronizando { get; set; }

    [RelayCommand]
    public async Task SincronizarAsync()
    {
        var r = await _sincronizador.SincronizarAsync();
        await RegistrarAsync(r);
    }

    /// <summary>Guarda o resultado (inclusive o da primeira sincronização após vincular) e refaz a barra.</summary>
    public async Task RegistrarAsync(ResultadoCelular resultado)
    {
        _ultimo = resultado;
        await AtualizarAsync();
        Sincronizou?.Invoke(this, EventArgs.Empty);
    }

    public async Task AtualizarAsync()
    {
        var estado = await _servico.ObterEstadoAsync();
        var pendentes = estado.Revogado ? await _servico.PendentesAsync() : 0;
        var barra = BarraStatus.Montar(estado, _ultimo, pendentes, _versao.Codigo, _relogio.AgoraUtc, TimeZoneInfo.Local);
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

    [RelayCommand]
    private async Task AcaoAsync()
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
}
