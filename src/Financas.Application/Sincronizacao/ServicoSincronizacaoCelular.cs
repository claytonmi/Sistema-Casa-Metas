using Financas.Application.Abstracoes;
using Financas.Application.Recorrencias;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Sync.Contratos;

namespace Financas.Application.Sincronizacao;

/// <param name="UltimaSincronizacao">Última sincronização bem-sucedida (UTC), inclusive quando esta falhou.</param>
/// <param name="AvisoRelogio">O relógio do celular difere do PC em mais de 5 minutos.</param>
public record ResultadoSync(
    bool Sucesso, DateTime? UltimaSincronizacao, bool AvisoRelogio, int? VersaoAppDisponivel, string? TokenDownloadApp, string? Erro)
{
    /// <summary>Depois de um sucesso: lançamentos e regras que o PC não aceitou e continuam na fila de envio.</summary>
    public int NaoAceitas { get; init; }
}

/// <summary>
/// Lado celular da sincronização (spec §8.3). O PC é a autoridade: o que ele devolve é gravado como veio, sem
/// mesclagem no celular — exceto um lançamento ou regra editado aqui depois de o pedido sair, que não é sobrescrito.
/// </summary>
public class ServicoSincronizacaoCelular(
    IUnitOfWorkFactory fabrica, IRelogio relogio, RecorrenciaService recorrencias, IContextoSincronizacao contexto)
{
    public const string MensagemPcNaoEncontrado = "Computador não encontrado — confira se está no Wi-Fi de casa e o sistema aberto";
    public const string MensagemDesvinculado =
        "Este celular foi desvinculado do computador. Os dados continuam aqui; vincule de novo para voltar a sincronizar.";
    public const string MensagemSemVinculo = "Este celular ainda não está vinculado a um computador.";
    public const string MensagemOutraFamilia =
        "Este celular tem dados de outra família. Para vincular a esta, confirme o descarte dos dados deste celular.";

    public static readonly TimeSpan ToleranciaRelogio = TimeSpan.FromMinutes(5);

    public async Task<ResultadoSync> SincronizarAsync(ITransporteSincronizacao t, CancellationToken ct)
    {
        GarantirCelular();
        var estado = await ObterEstadoAsync();
        if (!estado.Vinculado) return Falha(estado, MensagemSemVinculo);
        if (estado.Revogado) return Falha(estado, MensagemDesvinculado);
        var dispositivo = estado.DispositivoId!.Value;

        try
        {
            // Sem época (primeira sincronização ou vínculo refeito): tudo o que o celular tem vai já nesta rodada.
            var enviouTudo = estado.Epoca is null;
            if (enviouTudo) await MarcarTudoPendenteAsync();
            var (resposta, agoraCelular, enviados) = await RodadaAsync(
                t, dispositivo, estado.Epoca ?? Guid.Empty, enviouTudo ? 0 : estado.Cursor, reenvioDeEpoca: enviouTudo, ct);

            if (!enviouTudo && resposta.Epoca != estado.Epoca)
            {
                // O banco do PC mudou de época (backup restaurado ou troca de PC). A carga completa desta resposta
                // NÃO é aplicada: ela traria versões antigas por cima de edições que só o celular ainda tem. Primeiro
                // o celular reenvia tudo, o PC mescla pelas regras normais, e só a resposta dessa segunda rodada vale.
                // No máximo uma rodada extra: a segunda resposta é aplicada mesmo que a época mude de novo.
                await MarcarTudoPendenteAsync();
                ct.ThrowIfCancellationRequested();
                (resposta, agoraCelular, enviados) = await RodadaAsync(t, dispositivo, resposta.Epoca, 0, reenvioDeEpoca: true, ct);
            }

            var ultima = await AplicarRespostaAsync(resposta, enviados);
            await recorrencias.CompletarJanelaAsync();

            var aviso = (ConversorRegistros.ParaUtc(resposta.AgoraPcUtc) - agoraCelular).Duration() > ToleranciaRelogio;
            return new ResultadoSync(true, ultima, aviso, resposta.VersaoAppDisponivel, resposta.TokenDownloadApp, null)
            {
                NaoAceitas = await PendentesAsync()
            };
        }
        catch (PcNaoEncontradoException)
        {
            return Falha(estado, MensagemPcNaoEncontrado);
        }
        catch (ErroSyncException ex) when (ex.Erro.Codigo == "revogado")
        {
            await using var uow = await fabrica.CriarAsync();
            await uow.Configuracoes.DefinirAsync(EstadoSincronizacao.ChaveRevogado, "true");
            await uow.SalvarAsync();
            return Falha(estado, MensagemDesvinculado);
        }
        catch (ErroSyncException ex)
        {
            return Falha(estado, ex.Erro.Mensagem);
        }
    }

    /// <summary>Lançamentos e regras ainda não aceitos pelo PC (categorias e usuários não contam: quem cuida deles é o PC).</summary>
    public async Task<int> PendentesAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        return (await uow.Lancamentos.PendentesEnvioAsync()).Count + (await uow.Recorrencias.PendentesEnvioAsync()).Count;
    }

    public async Task<EstadoSincronizacao> ObterEstadoAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        return await EstadoSincronizacao.LerAsync(uow.Configuracoes);
    }

    /// <summary>
    /// Grava o vínculo recebido do PC (a chave do dispositivo fica com quem chama, no armazenamento seguro) e zera
    /// época e cursor, para que a próxima sincronização seja uma troca completa — inclusive das alterações que
    /// ficaram pendentes enquanto o celular estava desvinculado. Vincular a outra família exige
    /// <paramref name="descartarDadosLocais"/>: os dados locais são apagados de verdade, para nunca irem a outra família.
    /// </summary>
    public async Task RegistrarVinculoAsync(
        RespostaVinculo r, Guid familiaId, string nomeFamilia, Guid usuarioId, string endereco, bool descartarDadosLocais = false)
    {
        GarantirCelular();
        ArgumentNullException.ThrowIfNull(r);
        await using var uow = await fabrica.CriarAsync();
        var atual = (await EstadoSincronizacao.LerAsync(uow.Configuracoes)).FamiliaId;
        var outraFamilia = atual is { } a && a != familiaId;
        if (outraFamilia && !descartarDadosLocais) throw new RegraNegocioException(MensagemOutraFamilia);

        await uow.ExecutarEmTransacaoAsync(async () =>
        {
            if (outraFamilia)
            {
                await uow.ApagarDadosSincronizaveisAsync();
                await uow.Configuracoes.DefinirAsync(EstadoSincronizacao.ChaveUltima, "");
            }
            var c = uow.Configuracoes;
            await c.DefinirAsync(EstadoSincronizacao.ChaveDispositivo, r.DispositivoId.ToString());
            await c.DefinirAsync(EstadoSincronizacao.ChaveFamiliaId, familiaId.ToString());
            await c.DefinirAsync(EstadoSincronizacao.ChaveFamiliaNome, nomeFamilia ?? "");
            await c.DefinirAsync(EstadoSincronizacao.ChaveUsuario, usuarioId.ToString());
            await c.DefinirAsync(EstadoSincronizacao.ChaveEndereco, endereco ?? "");
            await c.DefinirAsync(EstadoSincronizacao.ChaveRevogado, "false");
            await c.DefinirAsync(EstadoSincronizacao.ChaveEpoca, "");
            await c.DefinirAsync(EstadoSincronizacao.ChaveCursor, "0");
        });
    }

    /// <summary>Este serviço só roda no celular: no PC, vincular ou limpar destruiria o banco da família.</summary>
    private void GarantirCelular()
    {
        if (contexto.Papel != PapelBanco.Celular)
            throw new InvalidOperationException("A sincronização do celular não pode ser usada no banco do computador.");
    }

    private static ResultadoSync Falha(EstadoSincronizacao estado, string erro) => new(false, estado.Ultima, false, null, null, erro);

    /// <returns>
    /// A resposta, a hora do celular no pedido e o AlteradoEm (ticks UTC) de cada lançamento e regra enviados — a foto
    /// usada ao aplicar a resposta para não sobrescrever o que foi editado enquanto o pedido estava fora.
    /// </returns>
    private async Task<(RespostaSync Resposta, DateTime AgoraCelular, Dictionary<(string Tipo, Guid Id), long> Enviados)> RodadaAsync(
        ITransporteSincronizacao t, Guid dispositivo, Guid epoca, long cursor, bool reenvioDeEpoca, CancellationToken ct)
    {
        List<RegistroDto> alteracoes;
        Dictionary<(string Tipo, Guid Id), long> enviados;
        await using (var uow = await fabrica.CriarAsync())
        {
            var regras = await uow.Recorrencias.PendentesEnvioAsync();
            var lancamentos = await uow.Lancamentos.PendentesEnvioAsync();
            enviados = regras.Cast<EntidadeSincronizavel>().Concat(lancamentos)
                .ToDictionary(e => (ConversorRegistros.TipoDe(e), e.Id), e => ConversorRegistros.ParaUtc(e.AlteradoEm).Ticks);

            // Categorias e usuários usados pelo que vai subir vão junto: se o PC voltou a um backup anterior a eles, ele
            // os insere (só quando não existem — nunca sobrescreve, quem cuida deles é o PC) e aceita os lançamentos.
            var referencias = new List<EntidadeSincronizavel>();
            foreach (var id in regras.Select(r => r.UsuarioId).Concat(lancamentos.Select(l => l.UsuarioId)).Distinct())
                if (await uow.Usuarios.ObterIncluindoExcluidosAsync(id) is { } u) referencias.Add(u);
            foreach (var id in regras.Select(r => r.CategoriaId).Concat(lancamentos.Select(l => l.CategoriaId)).Distinct())
                if (await uow.Categorias.ObterIncluindoExcluidosAsync(id) is { } c) referencias.Add(c);

            // Usuários e categorias, depois regras, depois lançamentos. No reenvio de época as versões guardadas são de
            // outra época (o contador do PC recomeçou) e não significam nada: vão como 0, para que uma versão antiga
            // alta não passe por "baseada em versão posterior" (ex.: ressuscitar um pago que o PC excluiu ou estornou
            // depois da restauração).
            alteracoes = referencias.Concat(regras).Concat(lancamentos)
                .Select(ConversorRegistros.ParaDto)
                .Select(d => reenvioDeEpoca ? d with { Versao = 0 } : d)
                .ToList();
        }
        var agora = ConversorRegistros.ParaUtc(relogio.AgoraUtc);
        var resposta = await t.SincronizarAsync(new PedidoSync(Protocolo.Versao, dispositivo, epoca, cursor, agora, alteracoes), ct);
        return (resposta, agora, enviados);
    }

    /// <summary>
    /// Marca todos os lançamentos e regras para reenvio sem mexer nos carimbos (AlteradoEm continua o da última
    /// alteração real, para o PC decidir pela regra "último a alterar vence").
    /// </summary>
    private async Task MarcarTudoPendenteAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        uow.AplicandoRemoto = true;
        foreach (var r in await uow.Recorrencias.AlteradosDesdeAsync(long.MinValue)) r.PendenteEnvio = true;
        foreach (var l in await uow.Lancamentos.AlteradosDesdeAsync(long.MinValue)) l.PendenteEnvio = true;
        await uow.SalvarAsync();
    }

    /// <summary>
    /// Grava cada registro recebido como o PC o mandou (Versao e carimbos inclusive) e o tira da fila de envio; o que o
    /// PC não devolveu continua pendente. GeradoAte é local e não muda. Cursor, época e hora na mesma transação.
    /// Lançamento ou regra alterado no celular depois de o pedido sair (pendente, e não enviado ou com outro
    /// AlteradoEm em <paramref name="enviados"/>) não é sobrescrito: continua pendente e sobe na próxima.
    /// </summary>
    private async Task<DateTime> AplicarRespostaAsync(RespostaSync resposta, IReadOnlyDictionary<(string Tipo, Guid Id), long> enviados)
    {
        var agora = ConversorRegistros.ParaUtc(relogio.AgoraUtc);
        await using var uow = await fabrica.CriarAsync();
        await uow.ExecutarEmTransacaoAsync(async () =>
        {
            uow.AplicandoRemoto = true;
            var unicos = resposta.Registros
                .GroupBy(d => (d.Tipo, d.Id)).Select(g => g.Last())
                .Select(d => (Dto: d, Ordem: Ordem(d.Tipo)))
                .Where(x => x.Ordem >= 0) // tipo desconhecido (versão futura): ignorado
                .OrderBy(x => x.Ordem)
                .Select(x => x.Dto);

            foreach (var d in unicos)
            {
                EntidadeSincronizavel? local = d.Tipo switch
                {
                    ConversorRegistros.Tipos.Usuario => await uow.Usuarios.ObterIncluindoExcluidosAsync(d.Id),
                    ConversorRegistros.Tipos.Categoria => await uow.Categorias.ObterIncluindoExcluidosAsync(d.Id),
                    ConversorRegistros.Tipos.Recorrencia => await uow.Recorrencias.ObterIncluindoExcluidosAsync(d.Id),
                    _ => await uow.Lancamentos.ObterIncluindoExcluidosAsync(d.Id)
                };

                if (local is not null)
                {
                    if (local is Lancamento or Recorrencia && local.PendenteEnvio
                        && (!enviados.TryGetValue((d.Tipo, d.Id), out var enviadoEm)
                            || enviadoEm != ConversorRegistros.ParaUtc(local.AlteradoEm).Ticks))
                        continue;
                    ConversorRegistros.AplicarEm(d, local);
                    local.PendenteEnvio = false;
                    continue;
                }

                var novo = ConversorRegistros.Novo(d);
                novo.PendenteEnvio = false;
                switch (novo)
                {
                    case Usuario u: uow.Usuarios.Adicionar(u); break;
                    case Categoria c: uow.Categorias.Adicionar(c); break;
                    case Recorrencia r: uow.Recorrencias.Adicionar(r); break;
                    case Lancamento l: uow.Lancamentos.Adicionar(l); break;
                }
            }

            await uow.Configuracoes.DefinirAsync(EstadoSincronizacao.ChaveCursor, EstadoSincronizacao.Texto(resposta.NovoCursor));
            await uow.Configuracoes.DefinirAsync(EstadoSincronizacao.ChaveEpoca, resposta.Epoca.ToString());
            await uow.Configuracoes.DefinirAsync(EstadoSincronizacao.ChaveUltima, EstadoSincronizacao.Texto(agora));
        });
        return agora;
    }

    /// <summary>Referências antes de quem as usa: usuários, categorias, regras, lançamentos.</summary>
    private static int Ordem(string tipo) => tipo switch
    {
        ConversorRegistros.Tipos.Usuario => 0,
        ConversorRegistros.Tipos.Categoria => 1,
        ConversorRegistros.Tipos.Recorrencia => 2,
        ConversorRegistros.Tipos.Lancamento => 3,
        _ => -1
    };
}
