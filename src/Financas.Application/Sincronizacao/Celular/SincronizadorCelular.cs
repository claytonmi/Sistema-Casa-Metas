using Financas.Application.Abstracoes;
using Financas.Application.Usuarios;
using Financas.Sync.Contratos;
using Financas.Sync.Rede;

namespace Financas.Application.Sincronizacao.Celular;

/// <summary>Resultado de uma sincronização e o endereço do PC usado (para o link "Baixar" da nova versão).</summary>
public sealed record ResultadoCelular(ResultadoSync Sync, Uri? Pc);

public enum SituacaoConvite { Invalido, Valido, OutraFamilia }

/// <summary>Vínculo concluído (<paramref name="Resultado"/> = primeira sincronização) ou a mensagem para o usuário.</summary>
public sealed record ResultadoVinculo(ResultadoCelular? Resultado, string? Erro)
{
    public bool Sucesso => Erro is null;
}

/// <summary><paramref name="FamiliaAtual"/>: nome da família cujos dados o celular tem hoje (quando é outra).</summary>
public sealed record AnaliseConvite(SituacaoConvite Situacao, Convite? Convite, string? FamiliaAtual, int Pendentes)
{
    /// <summary>Pergunta feita antes de apagar os dados do celular para vinculá-lo a outra família.</summary>
    public string TextoConfirmacao
    {
        get
        {
            var pendentes = Pendentes switch
            {
                0 => "",
                1 => ", inclusive 1 alteração que não chegou ao computador",
                _ => $", inclusive {Pendentes} alterações que não chegaram ao computador"
            };
            return $"Este celular tem os dados da família \"{FamiliaAtual}\". Vincular à família \"{Convite?.NomeFamilia}\" " +
                   $"apaga deste celular todos os lançamentos e regras{pendentes}. Isso não pode ser desfeito.";
        }
    }
}

/// <summary>
/// Orquestra o lado celular fora da UI: sem Wi-Fi nem tenta a rede; com Wi-Fi, descoberta (2 s) → último endereço
/// conhecido → transporte HTTP (conexão em até 3 s) →
/// <see cref="ServicoSincronizacaoCelular"/>; e o vínculo por QR. Nunca roda duas sincronizações ao mesmo tempo:
/// chamadas que chegam durante uma sincronização (abrir, voltar ao app, botão ⟳) recebem o resultado da que já está
/// em andamento. O vínculo espera a sincronização em andamento terminar.
/// </summary>
public sealed class SincronizadorCelular(
    ServicoSincronizacaoCelular servico, IRedeCelular rede, ICofreChaves cofre, IUnitOfWorkFactory fabrica,
    IDispositivoLocal dispositivo, UsuarioVinculado usuario, IConectividade conectividade)
{
    public static readonly TimeSpan EsperaDescoberta = TimeSpan.FromSeconds(2);

    public const string MensagemQrInvalido =
        "Este QR não é de vínculo do Casa & Metas. No computador, abra \"Adicionar celular\" e leia o QR que aparece lá.";

    /// <summary>Texto mostrado para falhas inesperadas (o detalhe vai para <see cref="AoErro"/>, nunca para a tela).</summary>
    public const string MensagemErroInesperado = "Erro inesperado. Tente de novo.";

    /// <summary>Registro das exceções inesperadas (log do aparelho).</summary>
    public Action<Exception>? AoErro { get; set; }

    private readonly SemaphoreSlim _exclusivo = new(1, 1);
    private readonly object _trava = new();
    private Task<ResultadoCelular>? _emAndamento;

    /// <summary>
    /// Verdadeiro do início ao fim de cada sincronização, qualquer que seja a origem (a barra de status mostra
    /// "Sincronizando…"). Pode vir de qualquer thread.
    /// </summary>
    public event EventHandler<bool>? SincronizandoMudou;

    public bool Sincronizando { get; private set; }

    private int _compartilhadas;

    /// <summary>Chamadas de <see cref="SincronizarAsync"/> que receberam uma sincronização já em andamento (diagnóstico e testes).</summary>
    public int ChamadasCompartilhadas => Volatile.Read(ref _compartilhadas);

    /// <summary>Ao abrir o app: carimba as alterações locais com este dispositivo e lança como o usuário vinculado.</summary>
    public async Task<EstadoSincronizacao> CarregarAsync()
    {
        var estado = await servico.ObterEstadoAsync();
        dispositivo.Definir(estado.DispositivoId);
        usuario.Definir(estado.UsuarioId);
        return estado;
    }

    /// <summary>Lê o texto do QR e diz se é um convite válido e se ele levaria o celular para outra família.</summary>
    public Task<AnaliseConvite> AnalisarAsync(string? textoQr) => Task.Run(async () =>
    {
        if (string.IsNullOrWhiteSpace(textoQr) || !ConviteQr.TentarLer(textoQr.Trim(), out var convite))
            return new AnaliseConvite(SituacaoConvite.Invalido, null, null, 0);
        var estado = await servico.ObterEstadoAsync();
        if (estado.FamiliaId is { } atual && atual != convite.FamiliaId)
            return new AnaliseConvite(SituacaoConvite.OutraFamilia, convite, estado.NomeFamilia, await servico.PendentesAsync());
        return new AnaliseConvite(SituacaoConvite.Valido, convite, null, 0);
    });

    /// <summary>
    /// <see cref="VincularAsync"/> sem exceções: devolve a mensagem para o usuário (PC não encontrado, erro do PC,
    /// outra família sem confirmação ou, para qualquer outra falha, <see cref="MensagemErroInesperado"/>).
    /// </summary>
    public async Task<ResultadoVinculo> TentarVincularAsync(Convite convite, string nomeAparelho, bool descartarDadosLocais)
    {
        try
        {
            return new ResultadoVinculo(await VincularAsync(convite, nomeAparelho, descartarDadosLocais, CancellationToken.None), null);
        }
        catch (PcNaoEncontradoException)
        {
            return new ResultadoVinculo(null, ServicoSincronizacaoCelular.MensagemPcNaoEncontrado);
        }
        catch (ErroSyncException ex)
        {
            return new ResultadoVinculo(null, ex.Erro.Mensagem);
        }
        catch (RegraNegocioException ex)
        {
            return new ResultadoVinculo(null, ex.Message);
        }
        catch (Exception ex)
        {
            AoErro?.Invoke(ex);
            return new ResultadoVinculo(null, MensagemErroInesperado);
        }
    }

    /// <summary>
    /// Troca o código do QR pela chave, grava vínculo e chave, passa a carimbar com o novo dispositivo e a lançar
    /// como o usuário do convite, e faz a primeira sincronização. Erros de rede/PC sobem como
    /// <see cref="ErroSyncException"/> ou <see cref="PcNaoEncontradoException"/>; outra família sem
    /// <paramref name="descartarDadosLocais"/> sobe como <see cref="RegraNegocioException"/>. Roda fora da thread de
    /// quem chama (o descarte de dados e a gravação do banco não travam a tela).
    /// </summary>
    public Task<ResultadoCelular> VincularAsync(Convite convite, string nomeAparelho, bool descartarDadosLocais, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(convite);
        return Task.Run(async () =>
        {
            await _exclusivo.WaitAsync(ct);
            try
            {
                var estado = await servico.ObterEstadoAsync();
                if (estado.FamiliaId is { } atual && atual != convite.FamiliaId && !descartarDadosLocais)
                    throw new RegraNegocioException(ServicoSincronizacaoCelular.MensagemOutraFamilia); // antes de gastar o código

                var resposta = await rede.VincularAsync(convite, nomeAparelho, ct);

                // Chave antes do estado: uma falha não pode deixar o celular "vinculado sem chave". Se gravar o
                // estado falhar, a chave anterior volta (o vínculo antigo continua funcionando).
                var chaveAnterior = await cofre.LerAsync();
                await cofre.GravarAsync(resposta.ChaveDispositivo);
                try
                {
                    await servico.RegistrarVinculoAsync(resposta, convite.FamiliaId, resposta.NomeFamilia, convite.UsuarioId,
                        convite.BaseUrl.ToString(), descartarDadosLocais);
                }
                catch
                {
                    if (chaveAnterior is { Length: > 0 }) await cofre.GravarAsync(chaveAnterior);
                    throw;
                }

                await using (var uow = await fabrica.CriarAsync())
                {
                    await uow.Configuracoes.DefinirAsync(UsuarioAtualService.Chave, convite.UsuarioId.ToString());
                    await uow.SalvarAsync();
                }
                dispositivo.Definir(resposta.DispositivoId);
                usuario.Definir(convite.UsuarioId);
            }
            finally
            {
                _exclusivo.Release();
            }
            return await SincronizarAsync();
        }, ct);
    }

    /// <summary>Sincroniza agora, ou devolve a sincronização que já está em andamento. Não lança: falhas vêm no resultado.</summary>
    public Task<ResultadoCelular> SincronizarAsync()
    {
        TaskCompletionSource<ResultadoCelular> tcs;
        lock (_trava)
        {
            if (_emAndamento is { } t)
            {
                Interlocked.Increment(ref _compartilhadas);
                return t;
            }
            tcs = new TaskCompletionSource<ResultadoCelular>(TaskCreationOptions.RunContinuationsAsynchronously);
            _emAndamento = tcs.Task;
        }
        // Fora da thread de quem chama (a UI): o SQLite "assíncrono" é síncrono e a primeira carga pode ser grande.
        _ = Task.Run(() => RodarAsync(tcs));
        return tcs.Task;
    }

    /// <summary>
    /// Sincronização do WorkManager: sem vínculo, desvinculado ou sem Wi-Fi termina sem tocar na rede e devolve null;
    /// senão, o mesmo <see cref="SincronizarAsync"/> (junta-se a uma que já esteja em andamento). Não lança.
    /// </summary>
    public async Task<ResultadoCelular?> SincronizarEmSegundoPlanoAsync()
    {
        try
        {
            var estado = await Task.Run(servico.ObterEstadoAsync);
            if (!PoliticaSincronizacao.DeveSincronizarEmSegundoPlano(estado, conectividade.TemRedeLocal)) return null;
            return await SincronizarAsync();
        }
        catch (Exception ex)
        {
            AoErro?.Invoke(ex);
            return null;
        }
    }

    private async Task RodarAsync(TaskCompletionSource<ResultadoCelular> tcs)
    {
        ResultadoCelular r;
        try
        {
            r = await ExecutarAsync();
        }
        catch (Exception ex)
        {
            AoErro?.Invoke(ex);
            DateTime? ultima = null;
            try { ultima = (await servico.ObterEstadoAsync()).Ultima; } catch (Exception) { /* o banco é a causa */ }
            r = new ResultadoCelular(new ResultadoSync(false, ultima, false, null, null, MensagemErroInesperado), null);
        }
        lock (_trava) _emAndamento = null; // antes de completar: quem chamar depois começa uma nova
        tcs.SetResult(r);
    }

    private async Task<ResultadoCelular> ExecutarAsync()
    {
        await _exclusivo.WaitAsync();
        Mudar(true);
        try
        {
            var ct = CancellationToken.None;
            var estado = await servico.ObterEstadoAsync();
            if (!estado.Vinculado) return Falha(estado, ServicoSincronizacaoCelular.MensagemSemVinculo);
            if (estado.Revogado) return Falha(estado, ServicoSincronizacaoCelular.MensagemDesvinculado);
            if (await cofre.LerAsync() is not { Length: > 0 } chave) return Falha(estado, TransporteHttp.MensagemNaoReconhecido);

            // Sem Wi-Fi (fora de casa, só dados móveis): o PC não está ao alcance. Não gasta os segundos da descoberta
            // nem da conexão; a mensagem já pede para conferir o Wi-Fi de casa.
            if (!conectividade.TemRedeLocal) return Falha(estado, ServicoSincronizacaoCelular.MensagemPcNaoEncontrado);

            Uri? achado;
            try { achado = await rede.ProcurarPcAsync(estado.FamiliaId!.Value, EsperaDescoberta, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { achado = null; } // sem rede: tenta o salvo

            var candidatos = new[] { achado, LerEndereco(estado.Endereco) }.OfType<Uri>().Distinct().ToList();
            if (candidatos.Count == 0) return Falha(estado, ServicoSincronizacaoCelular.MensagemPcNaoEncontrado);

            // Cada candidato é tentado até um aceitar. "PC não encontrado" e 401 (quem respondeu não conhece a nossa
            // chave: pode ser outra máquina no endereço, ou uma resposta forjada da descoberta) passam ao próximo;
            // qualquer outro erro do PC (revogado, protocolo...) encerra. Se ninguém aceitar e algum candidato
            // respondeu 401, vale "Vincule de novo": os dois candidatos são o PC da família achado pela descoberta e o
            // endereço guardado (o do QR ou o último que aceitou a chave).
            ResultadoSync r = null!;
            Uri usado = null!;
            ResultadoSync? recusado = null;
            Uri? recusadoPor = null;
            foreach (var pc in candidatos)
            {
                usado = pc;
                r = await servico.SincronizarAsync(rede.CriarTransporte(pc, estado.DispositivoId!.Value, chave), ct);
                if (r.Sucesso) break;
                if (r.Erro == TransporteHttp.MensagemNaoReconhecido)
                {
                    (recusado, recusadoPor) = (recusado ?? r, recusadoPor ?? pc);
                    continue;
                }
                if (r.Erro != ServicoSincronizacaoCelular.MensagemPcNaoEncontrado) break;
            }
            if (!r.Sucesso && r.Erro == ServicoSincronizacaoCelular.MensagemPcNaoEncontrado && recusado is not null)
                (r, usado) = (recusado, recusadoPor!);

            // Endereço só é guardado depois de o PC provar que tem a chave (sincronização aceita).
            if (r.Sucesso && usado.ToString() != estado.Endereco)
            {
                await using var uow = await fabrica.CriarAsync();
                await uow.Configuracoes.DefinirAsync(EstadoSincronizacao.ChaveEndereco, usado.ToString());
                await uow.SalvarAsync();
            }
            return new ResultadoCelular(r, usado);
        }
        finally
        {
            Mudar(false);
            _exclusivo.Release();
        }
    }

    /// <summary>Aceita a URL base gravada no vínculo (http://ip:porta/) ou só o host (porta padrão).</summary>
    public static Uri? LerEndereco(string? endereco)
    {
        if (string.IsNullOrWhiteSpace(endereco)) return null;
        if (Uri.TryCreate(endereco, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp)
            return new Uri(uri.GetLeftPart(UriPartial.Authority) + "/");
        return Uri.CheckHostName(endereco) != UriHostNameType.Unknown
            ? new UriBuilder(Uri.UriSchemeHttp, endereco, Protocolo.PortaTcp).Uri
            : null;
    }

    private void Mudar(bool sincronizando)
    {
        Sincronizando = sincronizando;
        SincronizandoMudou?.Invoke(this, sincronizando);
    }

    private ResultadoCelular Falha(EstadoSincronizacao estado, string erro) =>
        new(new ResultadoSync(false, estado.Ultima, false, null, null, erro), null);
}
