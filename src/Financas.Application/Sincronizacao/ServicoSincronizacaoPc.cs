using System.Globalization;
using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Sync.Contratos;

namespace Financas.Application.Sincronizacao;

/// <summary>Informa ao celular a versão do app que o PC tem para entregar (preenchido quando houver APK).</summary>
public interface IAppCelularDisponivel
{
    /// <summary>Versão do app disponível no PC e um token de download, ou nulos quando não há o que oferecer.</summary>
    (int? Versao, string? Token) Informar(Guid dispositivoId);
}

/// <summary>
/// Lado PC de uma rodada de sincronização (spec §8.3): aplica as alterações do celular pelas regras de
/// <see cref="DecisaoMesclagem"/>, limpa ocorrências geradas que caíram fora das suas regras e devolve o que o
/// celular ainda não tem. Tudo numa única transação.
/// </summary>
public class ServicoSincronizacaoPc(
    IUnitOfWorkFactory fabrica, IRelogio relogio, IArquivoEpoca arquivoEpoca, IAppCelularDisponivel? app = null)
{
    public const string ChaveEpoca = "Banco.Epoca";
    public const string ChaveUltimaVersao = "Sync.UltimaVersao";

    public async Task<RespostaSync> ProcessarAsync(PedidoSync p)
    {
        if (p.VersaoProtocolo != Protocolo.Versao)
            throw new ErroSyncException(Protocolo.ErroVersao(p.VersaoProtocolo, Protocolo.Versao));

        await using var uow = await fabrica.CriarAsync();
        var dispositivo = await uow.Dispositivos.ObterAsync(p.DispositivoId);
        if (dispositivo is null || dispositivo.Revogado)
            throw new ErroSyncException(new ErroSync("revogado", "Este celular não está vinculado a este computador."));

        RespostaSync? resposta = null;
        await uow.ExecutarEmTransacaoAsync(async () =>
        {
            // Antes de aplicar (que avança o contador): cursor do celular além do contador do PC prova que o
            // banco voltou no tempo (backup restaurado) — nova época, e a resposta vira carga completa.
            var epoca = await EpocaAtualAsync(uow);
            var versoesValidas = p.Epoca == epoca;
            if (versoesValidas && p.Cursor > await UltimaVersaoAsync(uow))
            {
                await GirarEpocaAsync(uow);
                versoesValidas = false;
            }

            // Versões de outra época (o contador recomeçou) não dizem em que estado do PC a alteração se baseou:
            // valem 0, para que um pago com versão antiga alta não vença uma exclusão ou um estorno explícitos mais novos.
            var alteracoes = versoesValidas ? p.Alteracoes : p.Alteracoes.Select(a => a with { Versao = 0 }).ToList();

            uow.AplicandoRemoto = true;
            await AplicarAlteracoesAsync(uow, alteracoes);
            await uow.SalvarAsync();

            // A limpeza é uma ação do próprio PC: os carimbos são os locais (AlteradoEm agora, Gerado falso).
            uow.AplicandoRemoto = false;
            await LimparGeradasForaDaRegraAsync(uow);
            dispositivo.UltimaSincronizacao = relogio.AgoraUtc;
            await uow.SalvarAsync();

            resposta = await MontarRespostaAsync(uow, p);

            // Marca, fora do banco, o maior cursor entregue (antes do commit: se ele falhar, a marca fica à frente
            // do banco e a próxima abertura gira a época — o lado seguro).
            var (_, cursorMaximo) = arquivoEpoca.Ler();
            arquivoEpoca.Gravar(resposta.Epoca, Math.Max(cursorMaximo, resposta.NovoCursor));
        });
        return resposta!;
    }

    private static async Task<Guid> EpocaAtualAsync(IUnitOfWork uow) =>
        Guid.TryParse(await uow.Configuracoes.ObterSemRastrearAsync(ChaveEpoca), out var epoca)
            ? epoca
            : throw new InvalidOperationException("A época do banco não foi definida.");

    /// <summary>Lido sem rastrear: o interceptor altera o contador por SQL, e uma cópia rastreada ficaria velha.</summary>
    private static async Task<long> UltimaVersaoAsync(IUnitOfWork uow)
    {
        var valor = await uow.Configuracoes.ObterSemRastrearAsync(ChaveUltimaVersao);
        return valor is null ? 0 : long.Parse(valor, CultureInfo.InvariantCulture);
    }

    private async Task GirarEpocaAsync(IUnitOfWork uow)
    {
        var nova = Guid.NewGuid();
        await uow.Configuracoes.DefinirAsync(ChaveEpoca, nova.ToString());
        await uow.SalvarAsync();
        arquivoEpoca.Gravar(nova, await UltimaVersaoAsync(uow));
    }

    /// <summary>
    /// Regras antes de lançamentos (chave estrangeira). Categorias e usuários do celular só entram quando faltam no PC
    /// e algum lançamento ou regra do lote os usa (ex.: PC voltou a um backup anterior a eles); os que o PC tem nunca
    /// são alterados pelo celular.
    /// </summary>
    private static async Task AplicarAlteracoesAsync(IUnitOfWork uow, IReadOnlyList<RegistroDto> alteracoes)
    {
        // Se o mesmo registro vier repetido, vale a última ocorrência no lote.
        var unicos = alteracoes.GroupBy(a => (a.Tipo, a.Id)).Select(g => g.Last()).ToList();

        await InserirReferenciasAusentesAsync(uow, unicos);

        foreach (var d in unicos.Where(a => a.Tipo == ConversorRegistros.Tipos.Recorrencia))
        {
            var local = await uow.Recorrencias.ObterIncluindoExcluidosAsync(d.Id);
            if (!DecisaoMesclagem.Aplicar(d, local)) continue;
            var novo = (Recorrencia)ConversorRegistros.Novo(d);
            if (!await ReferenciasExistemAsync(uow, novo.CategoriaId, novo.UsuarioId, null)) continue;
            if (local is null) uow.Recorrencias.Adicionar(novo);
            else ConversorRegistros.AplicarEm(d, local); // GeradoAte local fica como está
        }
        // As regras novas precisam estar no banco para as consultas de referência abaixo.
        await uow.SalvarAsync();

        foreach (var d in unicos.Where(a => a.Tipo == ConversorRegistros.Tipos.Lancamento))
        {
            var local = await uow.Lancamentos.ObterIncluindoExcluidosAsync(d.Id);
            if (!DecisaoMesclagem.Aplicar(d, local)) continue;
            var novo = (Lancamento)ConversorRegistros.Novo(d);
            if (!await ReferenciasExistemAsync(uow, novo.CategoriaId, novo.UsuarioId, novo.RecorrenciaId)) continue;
            if (local is null)
            {
                novo.VersaoPagamento = 0; // o PC é a autoridade: o carimbo grava a versão do pagamento
                uow.Lancamentos.Adicionar(novo);
            }
            else
            {
                var versaoPagamento = local.VersaoPagamento;
                ConversorRegistros.AplicarEm(d, local);
                local.VersaoPagamento = versaoPagamento;
            }
        }
    }

    private static async Task InserirSeAusenteAsync(IUnitOfWork uow, RegistroDto d)
    {
        switch (d.Tipo)
        {
            case ConversorRegistros.Tipos.Usuario when await uow.Usuarios.ObterIncluindoExcluidosAsync(d.Id) is null:
                uow.Usuarios.Adicionar((Usuario)ConversorRegistros.Novo(d));
                break;
            case ConversorRegistros.Tipos.Categoria when await uow.Categorias.ObterIncluindoExcluidosAsync(d.Id) is null:
                uow.Categorias.Adicionar((Categoria)ConversorRegistros.Novo(d));
                break;
        }
    }

    /// <summary>Insere os usuários e categorias do lote que faltam no PC e que algum lançamento ou regra do lote usa.</summary>
    private static async Task InserirReferenciasAusentesAsync(IUnitOfWork uow, List<RegistroDto> unicos)
    {
        var usados = new HashSet<Guid>();
        foreach (var d in unicos)
        {
            switch (d.Tipo)
            {
                case ConversorRegistros.Tipos.Lancamento:
                    var l = (Lancamento)ConversorRegistros.Novo(d);
                    usados.Add(l.CategoriaId);
                    usados.Add(l.UsuarioId);
                    break;
                case ConversorRegistros.Tipos.Recorrencia:
                    var r = (Recorrencia)ConversorRegistros.Novo(d);
                    usados.Add(r.CategoriaId);
                    usados.Add(r.UsuarioId);
                    break;
            }
        }

        foreach (var d in unicos.Where(a => a.Tipo is ConversorRegistros.Tipos.Usuario or ConversorRegistros.Tipos.Categoria))
            if (usados.Contains(d.Id)) await InserirSeAusenteAsync(uow, d);
        await uow.SalvarAsync();
    }

    /// <summary>
    /// Categoria, usuário e regra precisam existir no PC (mesmo excluídos ou desativados). Se não existirem,
    /// o registro é recusado e o estado do PC fica como está.
    /// </summary>
    private static async Task<bool> ReferenciasExistemAsync(IUnitOfWork uow, Guid categoriaId, Guid usuarioId, Guid? recorrenciaId) =>
        await uow.Categorias.ObterIncluindoExcluidosAsync(categoriaId) is not null
        && await uow.Usuarios.ObterIncluindoExcluidosAsync(usuarioId) is not null
        && (recorrenciaId is not { } r || await uow.Recorrencias.ObterIncluindoExcluidosAsync(r) is not null);

    /// <summary>
    /// Marca como excluída toda ocorrência gerada, pendente e nunca editada cuja regra esteja excluída ou que caia
    /// fora do intervalo da regra (antes do mês de início ou depois da data final — o mesmo critério do gerador).
    /// </summary>
    private static async Task LimparGeradasForaDaRegraAsync(IUnitOfWork uow)
    {
        var regras = new Dictionary<Guid, Recorrencia?>();
        foreach (var l in await uow.Lancamentos.GeradosPendentesAsync())
        {
            var id = l.RecorrenciaId!.Value;
            if (!regras.TryGetValue(id, out var regra))
                regras[id] = regra = await uow.Recorrencias.ObterIncluindoExcluidosAsync(id);
            if (regra is null || !ForaDaRegra(l, regra)) continue;
            l.Intencao = IntencaoAlteracao.ExclusaoEmLote;
            uow.Lancamentos.Remover(l);
        }
    }

    private static bool ForaDaRegra(Lancamento l, Recorrencia r) =>
        r.Excluido
        || Mes(l.DataVencimento) < Mes(r.DataInicio)
        || (r.DataFim is { } fim && l.DataVencimento > fim);

    private static int Mes(DateOnly d) => d.Year * 12 + d.Month - 1;

    private async Task<RespostaSync> MontarRespostaAsync(IUnitOfWork uow, PedidoSync p)
    {
        var epoca = await EpocaAtualAsync(uow);

        // Época diferente (inclusive vazia, na primeira sincronização): tudo, inclusive excluídos.
        var desde = p.Epoca == epoca ? p.Cursor : -1;
        var registros = new List<EntidadeSincronizavel>();
        registros.AddRange(await uow.Usuarios.AlteradosDesdeAsync(desde));
        registros.AddRange(await uow.Categorias.AlteradosDesdeAsync(desde));
        registros.AddRange(await uow.Recorrencias.AlteradosDesdeAsync(desde));
        registros.AddRange(await uow.Lancamentos.AlteradosDesdeAsync(desde));

        // Mais o estado atual de cada Id recebido, aplicado ou não, para o celular convergir com o PC.
        var presentes = registros.Select(e => (ConversorRegistros.TipoDe(e), e.Id)).ToHashSet();
        foreach (var (tipo, id) in p.Alteracoes.Select(a => (a.Tipo, a.Id)).Distinct())
        {
            if (presentes.Contains((tipo, id))) continue;
            EntidadeSincronizavel? atual = tipo switch
            {
                ConversorRegistros.Tipos.Lancamento => await uow.Lancamentos.ObterIncluindoExcluidosAsync(id),
                ConversorRegistros.Tipos.Recorrencia => await uow.Recorrencias.ObterIncluindoExcluidosAsync(id),
                ConversorRegistros.Tipos.Categoria => await uow.Categorias.ObterIncluindoExcluidosAsync(id),
                ConversorRegistros.Tipos.Usuario => await uow.Usuarios.ObterIncluindoExcluidosAsync(id),
                _ => null
            };
            if (atual is null) continue;
            registros.Add(atual);
            presentes.Add((tipo, id));
        }

        // Ordem pensando em quem aplica: usuários e categorias, depois regras, depois lançamentos.
        var ordenados = registros
            .OrderBy(e => e switch { Usuario => 0, Categoria => 1, Recorrencia => 2, _ => 3 })
            .ThenBy(e => e.Versao)
            .Select(ConversorRegistros.ParaDto)
            .ToList();

        var cursor = await UltimaVersaoAsync(uow);
        var (versaoApp, token) = app?.Informar(p.DispositivoId) ?? (null, null);
        return new RespostaSync(epoca, cursor, relogio.AgoraUtc, ordenados, versaoApp, token);
    }
}
