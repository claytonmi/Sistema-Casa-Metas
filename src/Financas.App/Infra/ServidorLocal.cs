using System.Net.Sockets;
using Financas.Application.Sincronizacao;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Sync.Servidor;
using Microsoft.AspNetCore.Connections;

namespace Financas.App.Infra;

/// <summary>
/// Liga o servidor de sincronização (TCP 47800) e o respondedor de descoberta (UDP 47801) do PC.
/// Porta ocupada não derruba o app: vira <see cref="Aviso"/>, mostrado em Configurações → Família.
/// Os serviços usados pelo servidor são singletons que abrem um contexto do banco por operação
/// (IUnitOfWorkFactory), por isso podem ser chamados das threads do Kestrel.
/// </summary>
public sealed class ServidorLocal(
    ServicoSincronizacaoPc sync, VinculoService vinculo, FamiliaService familia, IFonteApk apk, IRelogio relogio)
{
    public const int PortaTcp = 47800;
    public const int PortaUdp = 47801;

    private ServidorSincronizacao? _servidor;
    private CancellationTokenSource? _cancelarDescoberta;
    private Task? _descoberta;

    /// <summary>true quando o servidor TCP está escutando (vínculo e sincronização possíveis).</summary>
    public bool Ativo => _servidor is not null;

    /// <summary>Texto para o usuário quando algo não pôde ser ligado; null se tudo certo.</summary>
    public string? Aviso { get; private set; }

    /// <summary>Exige a família configurada (usa o Id dela na descoberta). Não lança: falhas viram <see cref="Aviso"/>.</summary>
    public async Task IniciarAsync()
    {
        if (_servidor is not null) return;
        var avisos = new List<string>();
        try
        {
            var familiaId = (await familia.ObterAsync()).Id;

            var servidor = new ServidorSincronizacao(sync, vinculo, familia, apk, relogio, RegistroErros.Gravar);
            try
            {
                // Fora da thread da interface: o bind do Kestrel é síncrono por dentro.
                await Task.Run(() => servidor.IniciarAsync(PortaTcp, CancellationToken.None));
                _servidor = servidor;
            }
            catch (Exception ex)
            {
                RegistroErros.Gravar(ex);
                avisos.Add(PortaEmUso(ex) ? $"Sincronização indisponível: porta {PortaTcp} em uso"
                    : $"Sincronização indisponível: {ex.Message}");
            }

            if (_servidor is not null)
            {
                var cts = new CancellationTokenSource();
                try
                {
                    // Laço iniciado fora da thread da interface: suas continuações não voltam para o Dispatcher
                    // (o OnExit espera por ele bloqueando essa thread). A porta ocupada lança já aqui.
                    var respondedor = new RespondedorDescoberta(familiaId, PortaTcp);
                    _descoberta = await Task.Run(() => Task.FromResult(respondedor.ExecutarAsync(PortaUdp, cts.Token)));
                    _cancelarDescoberta = cts;
                }
                catch (Exception ex)
                {
                    cts.Dispose();
                    RegistroErros.Gravar(ex);
                    avisos.Add(PortaEmUso(ex) ? $"Descoberta automática indisponível: porta {PortaUdp} em uso"
                        : $"Descoberta automática indisponível: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            RegistroErros.Gravar(ex);
            avisos.Add($"Sincronização indisponível: {ex.Message}");
        }

        Aviso = avisos.Count > 0 ? string.Join(Environment.NewLine, avisos) : null;
    }

    public async Task PararAsync()
    {
        if (Interlocked.Exchange(ref _cancelarDescoberta, null) is { } cts)
        {
            await cts.CancelAsync();
            try { if (_descoberta is not null) await _descoberta; }
            catch (Exception ex) { RegistroErros.Gravar(ex); }
            cts.Dispose();
            _descoberta = null;
        }
        if (Interlocked.Exchange(ref _servidor, null) is { } servidor)
        {
            try { await servidor.PararAsync(); }
            catch (Exception ex) { RegistroErros.Gravar(ex); }
        }
    }

    private static bool PortaEmUso(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is AddressInUseException
                || e is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse or SocketError.AccessDenied })
                return true;
        return false;
    }
}
