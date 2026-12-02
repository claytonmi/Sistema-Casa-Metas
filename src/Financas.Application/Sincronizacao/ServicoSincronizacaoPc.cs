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
public class ServicoSincronizacaoPc(IUnitOfWorkFactory fabrica, IRelogio relogio, IAppCelularDisponivel? app = null)
{
    public const string ChaveEpoca = "Banco.Epoca";
    public const string ChaveUltimaVersao = "Sync.UltimaVersao";

    public async Task<RespostaSync> ProcessarAsync(PedidoSync p)
    {
        if (p.VersaoProtocolo != Protocolo.Versao)
            throw new ErroSyncException(new ErroSync("protocolo", p.VersaoProtocolo < Protocolo.Versao
                ? "Atualize o app no celular."
                : "Atualize o sistema no Windows."));

        await using var uow = await fabrica.CriarAsync();
        var dispositivo = await uow.Dispositivos.ObterAsync(p.DispositivoId);
        if (dispositivo is null || dispositivo.Revogado)
            throw new ErroSyncException(new ErroSync("revogado", "Este celular não está vinculado a este computador."));

        RespostaSync? resposta = null;
        await uow.ExecutarEmTransacaoAsync(async () =>
        {
            uow.AplicandoRemoto = true;
            await AplicarAlteracoesAsync(uow, p.Alteracoes);
            await uow.SalvarAsync();

            // A limpeza é uma ação do próprio PC: os carimbos são os locais (AlteradoEm agora, Gerado falso).
            uow.AplicandoRemoto = false;
            await LimparGeradasForaDaRegraAsync(uow);
            dispositivo.UltimaSincronizacao = relogio.AgoraUtc;
            await uow.SalvarAsync();

            resposta = await MontarRespostaAsync(uow, p);
        });
        return resposta!;
    }

    /// <summary>Regras antes de lançamentos (chave estrangeira); categorias e usuários do celular são ignorados.</summary>
    private static async Task AplicarAlteracoesAsync(IUnitOfWork uow, IReadOnlyList<RegistroDto> alteracoes)
    {
        // Se o mesmo registro vier repetido, vale a última ocorrência no lote.
        var unicos = alteracoes.GroupBy(a => (a.Tipo, a.Id)).Select(g => g.Last()).ToList();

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
        var valor = await uow.Configuracoes.ObterAsync(ChaveEpoca);
        if (!Guid.TryParse(valor, out var epoca))
            throw new InvalidOperationException("A época do banco não foi definida.");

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

        var ultima = await uow.Configuracoes.ObterAsync(ChaveUltimaVersao);
        var cursor = ultima is null ? 0 : long.Parse(ultima, CultureInfo.InvariantCulture);
        var (versaoApp, token) = app?.Informar(p.DispositivoId) ?? (null, null);
        return new RespostaSync(epoca, cursor, relogio.AgoraUtc, ordenados, versaoApp, token);
    }
}
