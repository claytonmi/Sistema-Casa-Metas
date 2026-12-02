using System.Text.Json;
using Financas.Application;
using Financas.Application.Lancamentos;
using Financas.Application.Recorrencias;
using Financas.Application.Sincronizacao;
using Financas.Application.Tests.Infra;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Infrastructure;
using Financas.Infrastructure.Sincronizacao;
using Financas.Sync.Contratos;

namespace Financas.Sync.Tests;

/// <summary>Transporte em memória: serializa ida e volta (como na rede) e chama o PC direto.</summary>
public sealed class TransporteMemoria(ServicoSincronizacaoPc pc) : ITransporteSincronizacao
{
    public List<PedidoSync> Pedidos { get; } = [];
    /// <summary>O PC processa, mas a resposta se perde antes de chegar ao celular.</summary>
    public bool PerderProximaResposta { get; set; }
    public bool Desligado { get; set; }
    public int Chamadas { get; private set; }
    /// <summary>Número da chamada (1, 2, ...) em que o PC "some" antes de receber o pedido.</summary>
    public int? FalharNaChamada { get; set; }
    /// <summary>Roda depois de o celular montar o pedido e antes de a resposta chegar (uma vez; o teste limpa se quiser).</summary>
    public Func<Task>? DuranteAChamada { get; set; }

    public async Task<RespostaSync> SincronizarAsync(PedidoSync p, CancellationToken ct)
    {
        Chamadas++;
        if (DuranteAChamada is { } durante)
        {
            DuranteAChamada = null;
            await durante();
        }
        if (Desligado || Chamadas == FalharNaChamada) throw new PcNaoEncontradoException("Sem resposta do computador.");
        var pedido = Clonar(p);
        Pedidos.Add(pedido);
        var r = await pc.ProcessarAsync(pedido);
        if (PerderProximaResposta)
        {
            PerderProximaResposta = false;
            throw new PcNaoEncontradoException("A conexão caiu antes da resposta.");
        }
        return Clonar(r);
    }

    private static T Clonar<T>(T x) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(x))!;
}

/// <summary>Transporte que só lança o erro dado.</summary>
public sealed class TransporteComErro(Exception erro) : ITransporteSincronizacao
{
    public Task<RespostaSync> SincronizarAsync(PedidoSync p, CancellationToken ct) => Task.FromException<RespostaSync>(erro);
}

/// <summary>Repassa ao PC, mas troca a época de toda resposta por uma nova (PC "instável").</summary>
public sealed class TransporteEpocaSempreNova(ServicoSincronizacaoPc pc) : ITransporteSincronizacao
{
    public int Chamadas { get; private set; }

    public async Task<RespostaSync> SincronizarAsync(PedidoSync p, CancellationToken ct)
    {
        Chamadas++;
        var r = await pc.ProcessarAsync(p);
        return r with { Epoca = Guid.NewGuid() };
    }
}

public sealed class UsuarioFixo(Guid id) : IUsuarioAtual
{
    public Guid UsuarioId { get; } = id;
}

public sealed class Celular : IAsyncDisposable
{
    public required BancoTeste Banco { get; init; }
    public required ServicoSincronizacaoCelular Sync { get; init; }
    public required TransporteMemoria Transporte { get; init; }
    public required Guid UsuarioId { get; init; }
    public LancamentoService Lancamentos => new(Banco.Fabrica, Banco.Relogio, new UsuarioFixo(UsuarioId));
    public EdicaoService Edicao => new(Banco.Fabrica);
    public RecorrenciaService Recorrencias => new(Banco.Fabrica, Banco.Relogio);
    public RelogioFalso Relogio => Banco.Relogio;

    public Task<ResultadoSync> SincronizarAsync() => Sync.SincronizarAsync(Transporte, CancellationToken.None);

    public async Task<ResultadoSync> SincronizarOkAsync()
    {
        var r = await SincronizarAsync();
        Assert.True(r.Sucesso, r.Erro);
        return r;
    }

    public ValueTask DisposeAsync() => Banco.DisposeAsync();
}

public sealed class Cenario : IAsyncDisposable
{
    public const string Endereco = "192.168.0.10";

    public required BancoTeste Pc { get; init; }
    public required ServicoSincronizacaoPc ServicoPc { get; init; }
    public required VinculoService Vinculo { get; init; }
    public required Guid FamiliaId { get; init; }
    public required Guid Ana { get; init; }
    public required Guid Bia { get; init; }
    private readonly List<Celular> _celulares = [];

    public LancamentoService LancamentosPc => new(Pc.Fabrica, Pc.Relogio, new UsuarioFixo(Ana));
    public EdicaoService EdicaoPc => new(Pc.Fabrica);
    public RecorrenciaService RecorrenciasPc => new(Pc.Fabrica, Pc.Relogio);

    public static async Task<Cenario> CriarAsync()
    {
        var pc = await BancoTeste.CriarAsync();
        await new FamiliaService(pc.Fabrica).ConfigurarAsync("Casa Silva", "Ana");
        var (familiaId, _) = await new FamiliaService(pc.Fabrica).ObterAsync();
        var usuarios = new UsuarioService(pc.Fabrica);
        var ana = (await usuarios.TodosAsync(false)).Single().Id;
        var bia = await usuarios.AdicionarAsync("Bia");
        return new Cenario
        {
            Pc = pc,
            ServicoPc = new ServicoSincronizacaoPc(pc.Fabrica, pc.Relogio, new ArquivoEpoca(pc.Caminho)),
            Vinculo = new VinculoService(pc.Fabrica, pc.Relogio),
            FamiliaId = familiaId,
            Ana = ana,
            Bia = bia
        };
    }

    /// <summary>Celular novo, vinculado como um aparelho real (QR → código → chave) e já sincronizado uma vez.</summary>
    public async Task<Celular> NovoCelularAsync(Guid usuarioId, string nome = "Celular", bool sincronizar = true)
    {
        var banco = await BancoTeste.CriarAsync(papel: PapelBanco.Celular);
        banco.Relogio.Hoje = Pc.Relogio.Hoje;
        banco.Relogio.AgoraUtcFixo = Pc.Relogio.AgoraUtcFixo;
        var cel = new Celular
        {
            Banco = banco,
            Sync = new ServicoSincronizacaoCelular(banco.Fabrica, banco.Relogio, new RecorrenciaService(banco.Fabrica, banco.Relogio), banco.Contexto),
            Transporte = new TransporteMemoria(ServicoPc),
            UsuarioId = usuarioId
        };
        _celulares.Add(cel);
        await VincularAsync(cel, nome);
        if (sincronizar) await cel.SincronizarOkAsync();
        return cel;
    }

    public async Task VincularAsync(Celular cel, string nome = "Celular")
    {
        var codigo = Vinculo.AbrirJanela(cel.UsuarioId);
        var r = await Vinculo.ConcluirAsync(codigo, new PedidoVinculo(FamiliaId, cel.UsuarioId, nome));
        await cel.Sync.RegistrarVinculoAsync(r, FamiliaId, r.NomeFamilia, cel.UsuarioId, Endereco);
        cel.Banco.Contexto.DispositivoId = r.DispositivoId;
    }

    /// <summary>Muda o dia de todos os relógios (PC e celulares), ao meio-dia UTC.</summary>
    public void IrPara(DateOnly dia)
    {
        foreach (var r in _celulares.Select(c => c.Relogio).Append(Pc.Relogio))
        {
            r.Hoje = dia;
            r.AgoraUtcFixo = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var c in _celulares) await c.DisposeAsync();
        await Pc.DisposeAsync();
    }
}

public class CenariosTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 1);

    private static void Adiantar(RelogioFalso r, int minutos) => r.AgoraUtcFixo = r.AgoraUtc.AddMinutes(minutos);

    private static async Task<List<Lancamento>> LancamentosAsync(BancoTeste b)
    {
        await using var uow = await b.Fabrica.CriarAsync();
        return await uow.Lancamentos.AlteradosDesdeAsync(-1);
    }

    private static async Task<List<Recorrencia>> RecorrenciasAsync(BancoTeste b)
    {
        await using var uow = await b.Fabrica.CriarAsync();
        return await uow.Recorrencias.AlteradosDesdeAsync(-1);
    }

    private static async Task<Lancamento> LancamentoAsync(BancoTeste b, Guid id)
    {
        await using var uow = await b.Fabrica.CriarAsync();
        return (await uow.Lancamentos.ObterIncluindoExcluidosAsync(id))!;
    }

    private static async Task<Guid> CategoriaDespesaAsync(BancoTeste b)
    {
        await using var uow = await b.Fabrica.CriarAsync();
        return (await uow.Categorias.TodasAsync()).First(c => c.Tipo == TipoLancamento.Despesa && c.Ativa).Id;
    }

    private static NovoLancamento Unico(Guid categoria, string descricao, decimal valor, DateOnly venc) =>
        new(TipoLancamento.Despesa, descricao, valor, categoria, venc, TipoRepeticao.Unico);

    private static NovoLancamento Fixo(Guid categoria, string descricao, decimal valor, DateOnly venc) =>
        new(TipoLancamento.Despesa, descricao, valor, categoria, venc, TipoRepeticao.FixoMensal);

    /// <summary>Ocorrências vivas de cada mês (ano*12+mês) de uma descrição.</summary>
    private static async Task<Dictionary<int, int>> PorMesAsync(BancoTeste b, string descricao) =>
        (await LancamentosAsync(b)).Where(l => !l.Excluido && l.Descricao == descricao)
            .GroupBy(l => l.DataVencimento.Year * 12 + l.DataVencimento.Month)
            .ToDictionary(g => g.Key, g => g.Count());

    private static string Assinatura(Lancamento l) =>
        $"{l.Id}|{l.Excluido}|{l.Status}|{l.Valor}|{l.DataVencimento}|{l.Descricao}|{l.RecorrenciaId}|{l.UsuarioId}|{l.CategoriaId}|{l.Versao}|{l.AlteradoEm:O}";

    private static string Assinatura(Recorrencia r) =>
        $"{r.Id}|{r.Excluido}|{r.Valor}|{r.DataInicio}|{r.DataFim}|{r.DiaVencimento}|{r.Descricao}|{r.Versao}|{r.AlteradoEm:O}";

    /// <summary>Celular e PC com exatamente os mesmos lançamentos e regras (inclusive excluídos e versões).</summary>
    private static async Task AssertConvergeAsync(BancoTeste pc, Celular cel)
    {
        Assert.Equal(0, await cel.Sync.PendentesAsync());
        Assert.Equal((await LancamentosAsync(pc)).Select(Assinatura).Order(), (await LancamentosAsync(cel.Banco)).Select(Assinatura).Order());
        Assert.Equal((await RecorrenciasAsync(pc)).Select(Assinatura).Order(), (await RecorrenciasAsync(cel.Banco)).Select(Assinatura).Order());
    }

    // ---------------------------------------------------------------- cenários do plano

    [Fact]
    public async Task LancamentoNoCelular_ChegaAoPcEAoOutroCelular()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana, "Celular da Ana");
        var b = await c.NovoCelularAsync(c.Bia, "Celular da Bia");

        var cat = await CategoriaDespesaAsync(a.Banco);
        var id = await a.Lancamentos.CriarAsync(Unico(cat, "Feira", 87.35m, Hoje.AddDays(4)));
        Assert.Equal(1, await a.Sync.PendentesAsync());

        var r = await a.SincronizarOkAsync();
        Assert.False(r.AvisoRelogio);
        Assert.Equal(a.Relogio.AgoraUtc, r.UltimaSincronizacao);
        Assert.Equal(0, await a.Sync.PendentesAsync());

        var noPc = await LancamentoAsync(c.Pc, id);
        Assert.Equal(87.35m, noPc.Valor);
        Assert.Equal(c.Ana, noPc.UsuarioId);
        Assert.Equal((await a.Sync.ObterEstadoAsync()).DispositivoId, noPc.AlteradoPorDispositivo);

        await b.SincronizarOkAsync();
        var noB = await LancamentoAsync(b.Banco, id);
        Assert.Equal("Feira", noB.Descricao);
        Assert.Equal(c.Ana, noB.UsuarioId);
        Assert.False(noB.PendenteEnvio);
        // "Por": o celular da Bia conhece o usuário que lançou.
        await using (var uow = await b.Banco.Fabrica.CriarAsync())
            Assert.Equal("Ana", (await uow.Usuarios.ObterAsync(noB.UsuarioId))!.Nome);

        await AssertConvergeAsync(c.Pc, a);
        await AssertConvergeAsync(c.Pc, b);
    }

    [Fact]
    public async Task FixoCriadoNoCelular_JanelaNosDoisLados_ZeroDuplicatas()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);
        var b = await c.NovoCelularAsync(c.Bia);

        var cat = await CategoriaDespesaAsync(a.Banco);
        await a.Lancamentos.CriarAsync(Fixo(cat, "Luz", 150m, new DateOnly(2026, 12, 10)));
        await a.SincronizarOkAsync();
        Assert.Equal(0, await c.RecorrenciasPc.CompletarJanelaAsync()); // o PC gera os mesmos Ids: nada novo
        await b.SincronizarOkAsync();

        // Três meses depois, PC e celular A completam a janela cada um do seu lado.
        c.IrPara(new DateOnly(2027, 3, 1));
        Assert.Equal(3, await c.RecorrenciasPc.CompletarJanelaAsync());
        Assert.Equal(3, await a.Recorrencias.CompletarJanelaAsync());
        await a.SincronizarOkAsync();
        await b.SincronizarOkAsync();
        await a.SincronizarOkAsync();

        foreach (var banco in new[] { c.Pc, a.Banco, b.Banco })
        {
            var porMes = await PorMesAsync(banco, "Luz");
            Assert.Equal(15, porMes.Count); // dez/2026 a fev/2028
            Assert.All(porMes.Values, n => Assert.Equal(1, n));
        }
        await AssertConvergeAsync(c.Pc, a);
        await AssertConvergeAsync(c.Pc, b);
    }

    [Fact]
    public async Task EdicaoConcorrente_UltimaVence()
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var l1 = await c.LancamentosPc.CriarAsync(Unico(cat, "Mercado", 100m, Hoje.AddDays(3)));
        var l2 = await c.LancamentosPc.CriarAsync(Unico(cat, "Farmácia", 50m, Hoje.AddDays(5)));
        var a = await c.NovoCelularAsync(c.Ana);
        var b = await c.NovoCelularAsync(c.Bia);

        AlteracaoLancamento Alt(string d, decimal v, int dias) => new(d, v, cat, Hoje.AddDays(dias), null);

        // l1: o celular edita antes, o PC depois → vale o PC. l2: o PC antes, o celular depois → vale o celular.
        Adiantar(a.Relogio, 10);
        await a.Edicao.EditarAsync(l1, Alt("Mercado", 111m, 3), EscopoAlteracao.SoEste);
        Adiantar(c.Pc.Relogio, 20);
        await c.EdicaoPc.EditarAsync(l1, Alt("Mercado", 222m, 3), EscopoAlteracao.SoEste);
        await c.EdicaoPc.EditarAsync(l2, Alt("Farmácia", 333m, 5), EscopoAlteracao.SoEste);
        Adiantar(a.Relogio, 20);
        await a.Edicao.EditarAsync(l2, Alt("Farmácia", 444m, 5), EscopoAlteracao.SoEste);

        await a.SincronizarOkAsync();
        await b.SincronizarOkAsync();

        foreach (var banco in new[] { c.Pc, a.Banco, b.Banco })
        {
            Assert.Equal(222m, (await LancamentoAsync(banco, l1)).Valor);
            Assert.Equal(444m, (await LancamentoAsync(banco, l2)).Valor);
        }
        await AssertConvergeAsync(c.Pc, a);
        await AssertConvergeAsync(c.Pc, b);
    }

    [Fact]
    public async Task BaixaNoCelular_EdicaoEmLoteNoPc_BaixaSobrevive()
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var dez = await c.LancamentosPc.CriarAsync(Fixo(cat, "Internet", 100m, new DateOnly(2026, 12, 10)));
        var jan = Ocorrencia(await RecorrenciaDeAsync(c.Pc, dez), new DateOnly(2027, 1, 10));
        var a = await c.NovoCelularAsync(c.Ana);
        var b = await c.NovoCelularAsync(c.Bia);

        Adiantar(a.Relogio, 10);
        await a.Lancamentos.DarBaixaAsync(jan, new DateOnly(2027, 1, 9), 100m);

        // Depois (no relógio), o PC edita todos os pendentes: lá janeiro ainda está pendente.
        Adiantar(c.Pc.Relogio, 20);
        await c.EdicaoPc.EditarAsync(dez, new AlteracaoLancamento("Internet", 130m, cat, new DateOnly(2026, 12, 15), null), EscopoAlteracao.Todos);

        await a.SincronizarOkAsync();
        await b.SincronizarOkAsync();

        foreach (var banco in new[] { c.Pc, a.Banco, b.Banco })
        {
            var j = await LancamentoAsync(banco, jan);
            Assert.Equal(StatusLancamento.Pago, j.Status);
            Assert.Equal(100m, j.ValorPago);
            Assert.False(j.Excluido);
            var fev = (await LancamentosAsync(banco)).Single(l => l.Descricao == "Internet" && l.DataVencimento.Month == 2);
            Assert.Equal(130m, fev.Valor);
            Assert.Equal(15, fev.DataVencimento.Day);
        }
        await AssertConvergeAsync(c.Pc, a);
        await AssertConvergeAsync(c.Pc, b);
    }

    [Fact]
    public async Task ExclusaoPropaga_ENaoRessuscitaNaGeracao()
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var dez = await c.LancamentosPc.CriarAsync(Fixo(cat, "Academia", 90m, new DateOnly(2026, 12, 5)));
        var rec = await RecorrenciaDeAsync(c.Pc, dez);
        var mar = Ocorrencia(rec, new DateOnly(2027, 3, 5));
        var a = await c.NovoCelularAsync(c.Ana);

        await a.Edicao.ExcluirAsync(mar, EscopoAlteracao.SoEste);
        await a.SincronizarOkAsync();
        Assert.True((await LancamentoAsync(c.Pc, mar)).Excluido);

        // O PC completa a janela e um celular novo (que gera a janela do zero) chega depois da exclusão.
        await c.RecorrenciasPc.CompletarJanelaAsync();
        var b = await c.NovoCelularAsync(c.Bia);
        c.IrPara(new DateOnly(2027, 2, 1));
        await c.RecorrenciasPc.CompletarJanelaAsync();
        await b.SincronizarOkAsync();
        await a.SincronizarOkAsync();
        await b.SincronizarOkAsync();

        foreach (var banco in new[] { c.Pc, a.Banco, b.Banco })
        {
            var todos = (await LancamentosAsync(banco)).Where(l => l.RecorrenciaId == rec).ToList();
            Assert.Single(todos, l => l.Id == mar);
            Assert.True(todos.Single(l => l.Id == mar).Excluido);
            Assert.DoesNotContain(todos, l => !l.Excluido && l.DataVencimento.Year == 2027 && l.DataVencimento.Month == 3);
            Assert.All((await PorMesAsync(banco, "Academia")).Values, n => Assert.Equal(1, n));
        }
        await AssertConvergeAsync(c.Pc, a);
        await AssertConvergeAsync(c.Pc, b);
    }

    [Fact]
    public async Task DivisaoNosDoisLadosMesmoMes_Converge()
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var dez = await c.LancamentosPc.CriarAsync(Fixo(cat, "Aluguel", 1000m, new DateOnly(2026, 12, 10)));
        var rec = await RecorrenciaDeAsync(c.Pc, dez);
        var mar = Ocorrencia(rec, new DateOnly(2027, 3, 10));
        var a = await c.NovoCelularAsync(c.Ana);

        Adiantar(a.Relogio, 10);
        await a.Edicao.EditarAsync(mar, new AlteracaoLancamento("Aluguel", 1100m, cat, new DateOnly(2027, 3, 12), null), EscopoAlteracao.EsteEProximos);
        Adiantar(c.Pc.Relogio, 20);
        await c.EdicaoPc.EditarAsync(mar, new AlteracaoLancamento("Aluguel", 1200m, cat, new DateOnly(2027, 3, 12), null), EscopoAlteracao.EsteEProximos);

        await a.SincronizarOkAsync();
        var b = await c.NovoCelularAsync(c.Bia);
        await a.SincronizarOkAsync();
        Assert.Equal(0, await c.RecorrenciasPc.CompletarJanelaAsync());

        foreach (var banco in new[] { c.Pc, a.Banco, b.Banco })
        {
            var vivos = (await LancamentosAsync(banco)).Where(l => !l.Excluido && l.Descricao == "Aluguel").ToList();
            Assert.Equal(12, vivos.Count);
            Assert.All((await PorMesAsync(banco, "Aluguel")).Values, n => Assert.Equal(1, n));
            Assert.All(vivos.Where(l => l.DataVencimento >= new DateOnly(2027, 3, 1)), l => Assert.Equal(1200m, l.Valor));
            Assert.All(vivos.Where(l => l.DataVencimento < new DateOnly(2027, 3, 1)), l => Assert.Equal(1000m, l.Valor));
            Assert.Equal(2, (await RecorrenciasAsync(banco)).Count);
        }
        await AssertConvergeAsync(c.Pc, a);
        await AssertConvergeAsync(c.Pc, b);
    }

    [Fact]
    public async Task RegraEncerradaNumLado_JanelaCompletadaNoOutro_ExcedentesSomem()
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var dez = await c.LancamentosPc.CriarAsync(Fixo(cat, "Escola", 700m, new DateOnly(2026, 12, 10)));
        var rec = await RecorrenciaDeAsync(c.Pc, dez);
        var a = await c.NovoCelularAsync(c.Ana);

        // O celular está em fevereiro e completa a janela até jan/2028; o PC encerra a regra a partir de março.
        c.IrPara(new DateOnly(2027, 2, 1));
        Assert.Equal(2, await a.Recorrencias.CompletarJanelaAsync());
        await c.EdicaoPc.EncerrarRepeticaoAsync(rec, new DateOnly(2027, 3, 1));

        await a.SincronizarOkAsync();
        await a.SincronizarOkAsync();
        Assert.Equal(0, await c.RecorrenciasPc.CompletarJanelaAsync());

        foreach (var banco in new[] { c.Pc, a.Banco })
        {
            var vivos = (await LancamentosAsync(banco)).Where(l => !l.Excluido && l.RecorrenciaId == rec)
                .Select(l => l.DataVencimento).Order().ToList();
            Assert.Equal([new DateOnly(2026, 12, 10), new DateOnly(2027, 1, 10), new DateOnly(2027, 2, 10)], vivos);
        }
        await AssertConvergeAsync(c.Pc, a);
    }

    [Fact]
    public async Task BancoDoPcRestaurado_CelularReenviaTudo_NadaSePerde()
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var l0 = await c.LancamentosPc.CriarAsync(Unico(cat, "Gás", 120m, Hoje.AddDays(2)));
        var a = await c.NovoCelularAsync(c.Ana);
        var b = await c.NovoCelularAsync(c.Bia);

        var backup = Path.Combine(c.Pc.Pasta, "backup.db");
        File.Copy(c.Pc.Caminho, backup);

        // Depois do backup: A cria e paga, edita um antigo; tudo chega ao PC e ao B.
        Adiantar(a.Relogio, 10);
        var l1 = await a.Lancamentos.CriarAsync(Unico(cat, "Padaria", 30m, Hoje.AddDays(1)));
        await a.Lancamentos.DarBaixaAsync(l1, Hoje, 30m);
        await a.Edicao.EditarAsync(l0, new AlteracaoLancamento("Gás", 999m, cat, Hoje.AddDays(2), null), EscopoAlteracao.SoEste);
        await a.SincronizarOkAsync();
        await b.SincronizarOkAsync();

        // O backup volta por cima do banco do PC.
        File.Copy(backup, c.Pc.Caminho, overwrite: true);
        await new DbInicializador(c.Pc.Caminho, PapelBanco.Pc, c.Pc.Relogio).InicializarAsync();
        Assert.Null(await LancamentoAsync(c.Pc, l1));

        // A ainda cria um lançamento antes de sincronizar de novo.
        var l3 = await a.Lancamentos.CriarAsync(Unico(cat, "Táxi", 45m, Hoje.AddDays(1)));
        await b.SincronizarOkAsync();
        await a.SincronizarOkAsync();
        await b.SincronizarOkAsync();

        var pcL0 = await LancamentoAsync(c.Pc, l0);
        Assert.Equal(999m, pcL0.Valor);
        var pcL1 = await LancamentoAsync(c.Pc, l1);
        Assert.Equal(StatusLancamento.Pago, pcL1.Status);
        Assert.NotNull(await LancamentoAsync(c.Pc, l3));
        Assert.Equal(3, (await LancamentosAsync(c.Pc)).Count(l => !l.Excluido));
        await AssertConvergeAsync(c.Pc, a);
        await AssertConvergeAsync(c.Pc, b);
    }

    [Fact]
    public async Task Desvinculado_DadosFicam_RevinculadoMesmaFamilia_EnviaPendentes()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);
        var cat = await CategoriaDespesaAsync(a.Banco);
        var l1 = await a.Lancamentos.CriarAsync(Unico(cat, "Livro", 60m, Hoje.AddDays(1)));
        await a.SincronizarOkAsync();

        var antigo = (await a.Sync.ObterEstadoAsync()).DispositivoId!.Value;
        await new DispositivoService(c.Pc.Fabrica).RevogarAsync(antigo);
        var l2 = await a.Lancamentos.CriarAsync(Unico(cat, "Cinema", 40m, Hoje.AddDays(2)));

        var r = await a.SincronizarAsync();
        Assert.False(r.Sucesso);
        Assert.False(string.IsNullOrWhiteSpace(r.Erro));
        Assert.True((await a.Sync.ObterEstadoAsync()).Revogado);
        Assert.Equal(1, await a.Sync.PendentesAsync());
        Assert.NotNull(await LancamentoAsync(a.Banco, l1));
        Assert.NotNull(await LancamentoAsync(a.Banco, l2));
        Assert.Null(await LancamentoAsync(c.Pc, l2));

        // Desvinculado, nem tenta de novo; os dados continuam.
        var pedidos = a.Transporte.Pedidos.Count;
        Assert.False((await a.SincronizarAsync()).Sucesso);
        Assert.Equal(pedidos, a.Transporte.Pedidos.Count);

        await c.VincularAsync(a);
        var estado = await a.Sync.ObterEstadoAsync();
        Assert.False(estado.Revogado);
        Assert.NotEqual(antigo, estado.DispositivoId);

        await a.SincronizarOkAsync();
        Assert.Equal(40m, (await LancamentoAsync(c.Pc, l2)).Valor);
        Assert.Equal(2, (await LancamentosAsync(c.Pc)).Count);
        await AssertConvergeAsync(c.Pc, a);
    }

    [Fact]
    public async Task RespostaPerdida_ReenvioConvergeSemDuplicar()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);
        var cat = await CategoriaDespesaAsync(a.Banco);
        var l = await a.Lancamentos.CriarAsync(Unico(cat, "Pizza", 70m, Hoje.AddDays(1)));
        await a.Lancamentos.CriarAsync(Fixo(cat, "Streaming", 40m, Hoje.AddDays(9)));
        var antes = await a.Sync.ObterEstadoAsync();

        a.Transporte.PerderProximaResposta = true;
        var r = await a.SincronizarAsync();
        Assert.False(r.Sucesso);
        Assert.Equal(ServicoSincronizacaoCelular.MensagemPcNaoEncontrado, r.Erro);
        Assert.Equal(14, await a.Sync.PendentesAsync()); // 1 único + 1 regra + 12 ocorrências
        Assert.Equal(antes, await a.Sync.ObterEstadoAsync());
        var versaoNoPc = (await LancamentoAsync(c.Pc, l)).Versao;

        await a.SincronizarOkAsync();
        Assert.Equal(versaoNoPc, (await LancamentoAsync(c.Pc, l)).Versao);
        Assert.Single(await LancamentosAsync(c.Pc), x => x.Descricao == "Pizza");
        Assert.All((await PorMesAsync(c.Pc, "Streaming")).Values, n => Assert.Equal(1, n));
        await AssertConvergeAsync(c.Pc, a);
    }

    [Fact]
    public async Task RelogioAtrasado_SincronizaEAvisa()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);
        a.Relogio.AgoraUtcFixo = c.Pc.Relogio.AgoraUtc.AddHours(-2);
        var cat = await CategoriaDespesaAsync(a.Banco);
        var l = await a.Lancamentos.CriarAsync(Unico(cat, "Uber", 25m, Hoje));

        var r = await a.SincronizarAsync();
        Assert.True(r.Sucesso);
        Assert.True(r.AvisoRelogio);
        Assert.NotNull(await LancamentoAsync(c.Pc, l));
        await AssertConvergeAsync(c.Pc, a);

        a.Relogio.AgoraUtcFixo = c.Pc.Relogio.AgoraUtc.AddMinutes(4);
        Assert.False((await a.SincronizarOkAsync()).AvisoRelogio);
    }

    [Fact]
    public async Task CategoriasEUsuarios_SoDescemDoPc()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);

        async Task<List<string>> NomesAsync(BancoTeste banco)
        {
            await using var uow = await banco.Fabrica.CriarAsync();
            return (await uow.Categorias.AlteradosDesdeAsync(-1)).Select(x => $"C|{x.Id}|{x.Nome}|{x.Ativa}|{x.Versao}")
                .Concat((await uow.Usuarios.AlteradosDesdeAsync(-1)).Select(x => $"U|{x.Id}|{x.Nome}|{x.Ativo}|{x.Versao}")).Order().ToList();
        }

        Assert.Equal(await NomesAsync(c.Pc), await NomesAsync(a.Banco));

        // O PC cria e altera; o celular recebe.
        var pets = await new Application.Categorias.CategoriaService(c.Pc.Fabrica).CriarAsync("Pets", TipoLancamento.Despesa, "#123456");
        await new UsuarioService(c.Pc.Fabrica).AdicionarAsync("Caio");
        await new UsuarioService(c.Pc.Fabrica).RenomearAsync(c.Bia, "Beatriz");
        await new Application.Categorias.CategoriaService(c.Pc.Fabrica).DefinirAtivaAsync(await CategoriaDespesaAsync(c.Pc), false);
        await a.SincronizarOkAsync();
        Assert.Equal(await NomesAsync(c.Pc), await NomesAsync(a.Banco));

        // Mesmo que algo mude localmente no celular, categoria e usuário nunca sobem.
        await using (var uow = await a.Banco.Fabrica.CriarAsync())
        {
            (await uow.Categorias.ObterAsync(pets))!.Nome = "Hackeada";
            (await uow.Usuarios.ObterAsync(c.Ana))!.Nome = "Intrusa";
            await uow.SalvarAsync();
        }
        Assert.Equal(0, await a.Sync.PendentesAsync());
        await a.SincronizarOkAsync();
        Assert.All(a.Transporte.Pedidos.SelectMany(p => p.Alteracoes),
            x => Assert.True(x.Tipo is ConversorRegistros.Tipos.Lancamento or ConversorRegistros.Tipos.Recorrencia));
        await using (var uow = await c.Pc.Fabrica.CriarAsync())
        {
            Assert.Equal("Pets", (await uow.Categorias.ObterAsync(pets))!.Nome);
            Assert.Equal("Ana", (await uow.Usuarios.ObterAsync(c.Ana))!.Nome);
        }
    }

    // ---------------------------------------------------------------- casos extras

    [Fact]
    public async Task RegistroNaoEcoadoPeloPc_ContinuaPendenteEAvisaNaBarra()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);
        var cat = await CategoriaDespesaAsync(a.Banco);

        // Uma regra que existe no celular mas (ainda) não no PC, e que não está na fila de envio.
        var orfa = new Recorrencia
        {
            Id = Guid.NewGuid(), Tipo = TipoRecorrencia.Parcelado, TipoLancamento = TipoLancamento.Despesa, Descricao = "Ração",
            Valor = 80m, CategoriaId = cat, UsuarioId = c.Ana, DataInicio = Hoje, DiaVencimento = Hoje.Day, TotalParcelas = 2
        };
        await using (var uow = await a.Banco.Fabrica.CriarAsync())
        {
            uow.AplicandoRemoto = true;
            uow.Recorrencias.Adicionar(orfa);
            await uow.SalvarAsync();
        }
        var l = Guid.NewGuid();
        await using (var uow = await a.Banco.Fabrica.CriarAsync())
        {
            uow.Lancamentos.Adicionar(new Lancamento
            {
                Id = l, Tipo = TipoLancamento.Despesa, Descricao = "Ração", Valor = 80m, CategoriaId = cat, UsuarioId = c.Ana,
                DataVencimento = Hoje.AddDays(1), RecorrenciaId = orfa.Id, NumeroParcela = 1
            });
            await uow.SalvarAsync();
        }

        var r = await a.SincronizarOkAsync();
        Assert.Null(await LancamentoAsync(c.Pc, l));
        Assert.True((await LancamentoAsync(a.Banco, l)).PendenteEnvio);
        Assert.Equal(1, await a.Sync.PendentesAsync());
        Assert.Equal(1, r.NaoAceitas);
        var barra = Application.Sincronizacao.Celular.BarraStatus.Montar(
            await a.Sync.ObterEstadoAsync(), new Application.Sincronizacao.Celular.ResultadoCelular(r, null), 0, 1,
            a.Relogio.AgoraUtc, TimeZoneInfo.Utc);
        Assert.Equal("1 alteração não aceita pelo computador", barra.Detalhe);

        // A regra chega ao PC; o lançamento, reenviado, é aceito.
        await using (var uow = await c.Pc.Fabrica.CriarAsync())
        {
            uow.Recorrencias.Adicionar(new Recorrencia
            {
                Id = orfa.Id, Tipo = orfa.Tipo, TipoLancamento = orfa.TipoLancamento, Descricao = orfa.Descricao, Valor = orfa.Valor,
                CategoriaId = cat, UsuarioId = c.Ana, DataInicio = orfa.DataInicio, DiaVencimento = orfa.DiaVencimento, TotalParcelas = 2
            });
            await uow.SalvarAsync();
        }
        r = await a.SincronizarOkAsync();
        Assert.Equal(0, r.NaoAceitas);
        Assert.Equal(80m, (await LancamentoAsync(c.Pc, l)).Valor);
        await AssertConvergeAsync(c.Pc, a);
    }

    [Fact]
    public async Task BancoRestaurado_CategoriaEUsuarioCriadosDepoisDoBackup_ChegamAoPcComOLancamento()
    {
        await using var c = await Cenario.CriarAsync();
        var antiga = await CategoriaDespesaAsync(c.Pc);
        string nomeAntiga;
        await using (var uow = await c.Pc.Fabrica.CriarAsync()) nomeAntiga = (await uow.Categorias.ObterAsync(antiga))!.Nome;
        var a = await c.NovoCelularAsync(c.Ana);
        var backup = Backup(c);

        // Depois do backup o PC cria uma categoria e um usuário; o celular os recebe e lança com eles.
        var pets = await new Application.Categorias.CategoriaService(c.Pc.Fabrica).CriarAsync("Pets", TipoLancamento.Despesa, "#123456");
        var caio = await new UsuarioService(c.Pc.Fabrica).AdicionarAsync("Caio");
        await a.SincronizarOkAsync();
        Adiantar(a.Relogio, 10);
        var l = await new LancamentoService(a.Banco.Fabrica, a.Relogio, new UsuarioFixo(caio))
            .CriarAsync(Unico(pets, "Ração", 80m, Hoje.AddDays(1)));
        var l2 = await a.Lancamentos.CriarAsync(Unico(antiga, "Feira", 50m, Hoje.AddDays(1)));
        // Mudança local numa categoria que o PC tem: não pode subir por cima da do PC.
        await using (var uow = await a.Banco.Fabrica.CriarAsync())
        {
            (await uow.Categorias.ObterAsync(antiga))!.Nome = "Hackeada";
            await uow.SalvarAsync();
        }

        // O PC volta ao backup: categoria e usuário somem de lá.
        await RestaurarAsync(c, backup);
        await using (var uow = await c.Pc.Fabrica.CriarAsync())
        {
            Assert.Null(await uow.Categorias.ObterIncluindoExcluidosAsync(pets));
            Assert.Null(await uow.Usuarios.ObterIncluindoExcluidosAsync(caio));
        }

        var r = await a.SincronizarOkAsync();

        Assert.Equal(0, r.NaoAceitas);
        await using (var uow = await c.Pc.Fabrica.CriarAsync())
        {
            var cat = await uow.Categorias.ObterAsync(pets);
            Assert.Equal(("Pets", TipoLancamento.Despesa, "#123456", true), (cat!.Nome, cat.Tipo, cat.Cor, cat.Ativa));
            Assert.Equal("Caio", (await uow.Usuarios.ObterAsync(caio))!.Nome);
            Assert.Equal(nomeAntiga, (await uow.Categorias.ObterAsync(antiga))!.Nome);
        }
        var pcL = await LancamentoAsync(c.Pc, l);
        Assert.Equal((pets, caio, 80m), (pcL.CategoriaId, pcL.UsuarioId, pcL.Valor));
        Assert.Equal(50m, (await LancamentoAsync(c.Pc, l2)).Valor);
        await AssertConvergeAsync(c.Pc, a);
        await using (var uow = await a.Banco.Fabrica.CriarAsync())
            Assert.Equal(nomeAntiga, (await uow.Categorias.ObterAsync(antiga))!.Nome); // o celular volta ao nome do PC
    }

    [Fact]
    public async Task EdicaoFeitaDuranteASincronizacao_NaoEhSobrescritaNemSaiDaFila()
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var l0 = await c.LancamentosPc.CriarAsync(Unico(cat, "Luz", 100m, Hoje.AddDays(2)));
        var a = await c.NovoCelularAsync(c.Ana);
        var l = await a.Lancamentos.CriarAsync(Unico(cat, "Feira", 50m, Hoje.AddDays(1)));
        Adiantar(c.Pc.Relogio, 1);
        await c.EdicaoPc.EditarAsync(l0, new AlteracaoLancamento("Luz", 200m, cat, Hoje.AddDays(2), null), EscopoAlteracao.SoEste);

        // Entre montar o pedido e aplicar a resposta, o celular edita o item enviado e um item que o PC mudou.
        a.Transporte.DuranteAChamada = async () =>
        {
            Adiantar(a.Relogio, 5);
            await a.Edicao.EditarAsync(l, new AlteracaoLancamento("Feira", 70m, cat, Hoje.AddDays(1), null), EscopoAlteracao.SoEste);
            await a.Edicao.EditarAsync(l0, new AlteracaoLancamento("Luz", 300m, cat, Hoje.AddDays(2), null), EscopoAlteracao.SoEste);
        };
        await a.SincronizarOkAsync();

        Assert.Equal(50m, (await LancamentoAsync(c.Pc, l)).Valor);
        var local = await LancamentoAsync(a.Banco, l);
        Assert.Equal((70m, true), (local.Valor, local.PendenteEnvio));
        var local0 = await LancamentoAsync(a.Banco, l0);
        Assert.Equal((300m, true), (local0.Valor, local0.PendenteEnvio));

        await a.SincronizarOkAsync();
        Assert.Equal(70m, (await LancamentoAsync(c.Pc, l)).Valor);
        Assert.Equal(300m, (await LancamentoAsync(c.Pc, l0)).Valor);
        await AssertConvergeAsync(c.Pc, a);
    }

    [Fact]
    public async Task PcNaoEncontrado_NaoMudaNada()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);
        var cat = await CategoriaDespesaAsync(a.Banco);
        await a.Lancamentos.CriarAsync(Unico(cat, "Café", 8m, Hoje));
        var antes = await a.Sync.ObterEstadoAsync();

        a.Transporte.Desligado = true;
        var r = await a.SincronizarAsync();

        Assert.False(r.Sucesso);
        Assert.Equal("Computador não encontrado — confira se está no Wi-Fi de casa e o sistema aberto", r.Erro);
        Assert.Equal(antes, await a.Sync.ObterEstadoAsync());
        Assert.Equal(1, await a.Sync.PendentesAsync());
    }

    [Fact]
    public async Task ErroDeProtocolo_DevolveMensagemDoPc()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);
        var antes = await a.Sync.ObterEstadoAsync();

        var r = await a.Sync.SincronizarAsync(
            new TransporteComErro(new ErroSyncException(new ErroSync("protocolo", "Atualize o app no celular."))), CancellationToken.None);

        Assert.False(r.Sucesso);
        Assert.Equal("Atualize o app no celular.", r.Erro);
        Assert.Equal(antes, await a.Sync.ObterEstadoAsync());
    }

    [Fact]
    public async Task SemVinculo_NaoSincroniza()
    {
        await using var c = await Cenario.CriarAsync();
        await using var banco = await BancoTeste.CriarAsync(papel: PapelBanco.Celular);
        var svc = new ServicoSincronizacaoCelular(banco.Fabrica, banco.Relogio, new RecorrenciaService(banco.Fabrica, banco.Relogio), banco.Contexto);
        var t = new TransporteMemoria(c.ServicoPc);

        var r = await svc.SincronizarAsync(t, CancellationToken.None);

        Assert.False(r.Sucesso);
        Assert.False(string.IsNullOrWhiteSpace(r.Erro));
        Assert.Empty(t.Pedidos);
    }

    [Fact]
    public async Task EpocaMudandoSempre_NoMaximoUmaRodadaExtra()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);
        var t = new TransporteEpocaSempreNova(c.ServicoPc);

        var r = await a.Sync.SincronizarAsync(t, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(2, t.Chamadas);
    }

    [Fact]
    public async Task PrimeiraSincronizacao_RecebeTudoDoPc()
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        await c.LancamentosPc.CriarAsync(Fixo(cat, "Condomínio", 500m, new DateOnly(2026, 12, 8)));
        await c.LancamentosPc.CriarAsync(Unico(cat, "Presente", 90m, Hoje.AddDays(10)));

        var a = await c.NovoCelularAsync(c.Ana);

        var estado = await a.Sync.ObterEstadoAsync();
        Assert.NotNull(estado.Epoca);
        Assert.True(estado.Cursor > 0);
        Assert.NotNull(estado.Ultima);
        Assert.Equal(Cenario.Endereco, estado.Endereco);
        Assert.Equal(c.FamiliaId, estado.FamiliaId);
        Assert.Equal("Casa Silva", estado.NomeFamilia);
        Assert.Equal(c.Ana, estado.UsuarioId);
        await AssertConvergeAsync(c.Pc, a);
    }

    [Fact]
    public async Task VincularAOutraFamilia_SemDescartar_Recusa()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);
        var cat = await CategoriaDespesaAsync(a.Banco);
        await a.Lancamentos.CriarAsync(Unico(cat, "Feira", 50m, Hoje));

        await using var outra = await Cenario.CriarAsync();
        var codigo = outra.Vinculo.AbrirJanela(outra.Ana);
        var r = await outra.Vinculo.ConcluirAsync(codigo, new PedidoVinculo(outra.FamiliaId, outra.Ana, "Celular"));

        await Assert.ThrowsAsync<RegraNegocioException>(() =>
            a.Sync.RegistrarVinculoAsync(r, outra.FamiliaId, r.NomeFamilia, outra.Ana, "10.0.0.2"));

        var estado = await a.Sync.ObterEstadoAsync();
        Assert.Equal(c.FamiliaId, estado.FamiliaId);
        Assert.Single(await LancamentosAsync(a.Banco));
    }

    [Fact]
    public async Task VincularAOutraFamilia_Descartando_ApagaDadosLocaisENadaVaza()
    {
        await using var c = await Cenario.CriarAsync();
        var a = await c.NovoCelularAsync(c.Ana);
        var cat = await CategoriaDespesaAsync(a.Banco);
        await a.Lancamentos.CriarAsync(Unico(cat, "Feira", 50m, Hoje));
        await a.Lancamentos.CriarAsync(Fixo(cat, "Luz", 150m, Hoje.AddDays(9)));
        await a.SincronizarOkAsync();
        await a.Lancamentos.CriarAsync(Unico(cat, "Pendente", 10m, Hoje));

        await using var outra = await Cenario.CriarAsync();
        var codigo = outra.Vinculo.AbrirJanela(outra.Ana);
        var r = await outra.Vinculo.ConcluirAsync(codigo, new PedidoVinculo(outra.FamiliaId, outra.Ana, "Celular"));
        await a.Sync.RegistrarVinculoAsync(r, outra.FamiliaId, r.NomeFamilia, outra.Ana, "10.0.0.2", descartarDadosLocais: true);
        a.Banco.Contexto.DispositivoId = r.DispositivoId;

        Assert.Empty(await LancamentosAsync(a.Banco));
        Assert.Empty(await RecorrenciasAsync(a.Banco));
        await using (var uow = await a.Banco.Fabrica.CriarAsync())
        {
            Assert.Empty(await uow.Categorias.AlteradosDesdeAsync(-1));
            Assert.Empty(await uow.Usuarios.AlteradosDesdeAsync(-1));
        }
        Assert.Equal(0, await a.Sync.PendentesAsync());

        var t = new TransporteMemoria(outra.ServicoPc);
        Assert.True((await a.Sync.SincronizarAsync(t, CancellationToken.None)).Sucesso);
        Assert.Empty(await LancamentosAsync(outra.Pc));
        Assert.Empty(await LancamentosAsync(a.Banco));
        var estado = await a.Sync.ObterEstadoAsync();
        Assert.Equal(outra.FamiliaId, estado.FamiliaId);
        Assert.Equal(r.DispositivoId, estado.DispositivoId);
    }

    // ---------------------------------------------------------------- época: versões antigas e falhas no reenvio

    private static string Backup(Cenario c)
    {
        var backup = Path.Combine(c.Pc.Pasta, "backup-" + Guid.NewGuid().ToString("N") + ".db");
        File.Copy(c.Pc.Caminho, backup);
        return backup;
    }

    private static async Task RestaurarAsync(Cenario c, string backup)
    {
        File.Copy(backup, c.Pc.Caminho, overwrite: true);
        await new DbInicializador(c.Pc.Caminho, PapelBanco.Pc, c.Pc.Relogio).InicializarAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BancoRestaurado_PcExcluiOuEstornaPago_NaoRessuscita(bool estornar)
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var x = await c.LancamentosPc.CriarAsync(Unico(cat, "Seguro", 300m, Hoje.AddDays(2)));
        await c.LancamentosPc.DarBaixaAsync(x, Hoje, 300m);
        var a = await c.NovoCelularAsync(c.Ana);
        var b = await c.NovoCelularAsync(c.Bia);
        var backup = Backup(c);

        // Depois do backup o pago ganha uma versão nova (no contador antigo).
        Adiantar(a.Relogio, 10);
        await a.Edicao.EditarAsync(x, new AlteracaoLancamento("Seguro do carro", 300m, cat, Hoje.AddDays(2), null), EscopoAlteracao.SoEste);
        await a.SincronizarOkAsync();
        await b.SincronizarOkAsync();

        // Restaurado, o PC (contador recomeçado) exclui ou estorna o item explicitamente, depois no relógio.
        await RestaurarAsync(c, backup);
        Adiantar(c.Pc.Relogio, 20);
        if (estornar) await c.LancamentosPc.EstornarAsync(x);
        else await c.EdicaoPc.ExcluirAsync(x, EscopoAlteracao.SoEste);

        await a.SincronizarOkAsync();
        await b.SincronizarOkAsync();
        await a.SincronizarOkAsync();

        foreach (var banco in new[] { c.Pc, a.Banco, b.Banco })
        {
            var l = await LancamentoAsync(banco, x);
            if (estornar)
            {
                Assert.False(l.Excluido);
                Assert.Equal(StatusLancamento.Pendente, l.Status);
            }
            else Assert.True(l.Excluido);
        }
        await AssertConvergeAsync(c.Pc, a);
        await AssertConvergeAsync(c.Pc, b);
    }

    [Fact]
    public async Task BancoRestaurado_PagoPendenteDeEnvio_NaoVenceExclusaoMaisNovaDoPc()
    {
        // Rodada 1 (ainda na época antiga): o pago pendente sobe com a versão antiga, que não pode valer no PC restaurado.
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var x = await c.LancamentosPc.CriarAsync(Unico(cat, "IPVA", 800m, Hoje.AddDays(2)));
        var a = await c.NovoCelularAsync(c.Ana);
        var b = await c.NovoCelularAsync(c.Bia);
        var backup = Backup(c);

        Adiantar(a.Relogio, 5);
        await a.Edicao.EditarAsync(x, new AlteracaoLancamento("IPVA 2027", 800m, cat, Hoje.AddDays(2), null), EscopoAlteracao.SoEste);
        await a.SincronizarOkAsync();

        await RestaurarAsync(c, backup);
        Adiantar(a.Relogio, 10);
        await a.Lancamentos.DarBaixaAsync(x, Hoje, 800m); // fica pendente de envio
        Adiantar(c.Pc.Relogio, 20);
        await c.EdicaoPc.ExcluirAsync(x, EscopoAlteracao.SoEste); // exclusão explícita, mais nova

        await a.SincronizarOkAsync();
        await b.SincronizarOkAsync();
        await a.SincronizarOkAsync();

        foreach (var banco in new[] { c.Pc, a.Banco, b.Banco })
            Assert.True((await LancamentoAsync(banco, x)).Excluido);
        await AssertConvergeAsync(c.Pc, a);
        await AssertConvergeAsync(c.Pc, b);
    }

    [Fact]
    public async Task BancoRestaurado_EstornoPendenteNoCelular_PagamentoDoPcVence()
    {
        // Troca aceita: versões de outra época não comprovam que o estorno viu o pagamento, então o pagamento vence.
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var x = await c.LancamentosPc.CriarAsync(Unico(cat, "Dentista", 250m, Hoje.AddDays(2)));
        await c.LancamentosPc.DarBaixaAsync(x, Hoje, 250m);
        var a = await c.NovoCelularAsync(c.Ana);
        var b = await c.NovoCelularAsync(c.Bia);
        var backup = Backup(c);

        Adiantar(a.Relogio, 10);
        await a.Lancamentos.EstornarAsync(x); // fica pendente de envio
        // O PC anda depois do backup (e entrega o cursor ao B), para que a restauração de fato o leve para trás.
        await c.LancamentosPc.CriarAsync(Unico(cat, "Depois do backup", 10m, Hoje));
        await b.SincronizarOkAsync();
        await RestaurarAsync(c, backup);

        await a.SincronizarOkAsync();
        await b.SincronizarOkAsync();
        await a.SincronizarOkAsync();

        foreach (var banco in new[] { c.Pc, a.Banco, b.Banco })
        {
            var l = await LancamentoAsync(banco, x);
            Assert.Equal(StatusLancamento.Pago, l.Status);
            Assert.Equal(250m, l.ValorPago);
        }
        await AssertConvergeAsync(c.Pc, a);
        await AssertConvergeAsync(c.Pc, b);
    }

    [Fact]
    public async Task EpocaMudou_SegundaRodadaFalha_NadaSePerdeNemEhSobrescrito()
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        var l0 = await c.LancamentosPc.CriarAsync(Unico(cat, "Água", 80m, Hoje.AddDays(2)));
        var a = await c.NovoCelularAsync(c.Ana);
        var backup = Backup(c);

        Adiantar(a.Relogio, 10);
        await a.Edicao.EditarAsync(l0, new AlteracaoLancamento("Água", 95m, cat, Hoje.AddDays(2), null), EscopoAlteracao.SoEste);
        var l1 = await a.Lancamentos.CriarAsync(Unico(cat, "Bolo", 40m, Hoje.AddDays(1)));
        await a.SincronizarOkAsync();
        await RestaurarAsync(c, backup);
        var l2 = await a.Lancamentos.CriarAsync(Unico(cat, "Flores", 60m, Hoje.AddDays(1)));

        var antesLanc = (await LancamentosAsync(a.Banco)).Select(Assinatura).Order().ToList();
        var antesEstado = await a.Sync.ObterEstadoAsync();

        // Rodada 1 responde (época nova, descartada); a rodada 2 não chega ao PC.
        a.Transporte.FalharNaChamada = a.Transporte.Chamadas + 2;
        var r = await a.SincronizarAsync();

        Assert.False(r.Sucesso);
        Assert.Equal(ServicoSincronizacaoCelular.MensagemPcNaoEncontrado, r.Erro);
        Assert.Equal(antesLanc, (await LancamentosAsync(a.Banco)).Select(Assinatura).Order().ToList());
        Assert.Equal(antesEstado, await a.Sync.ObterEstadoAsync());
        Assert.Equal(95m, (await LancamentoAsync(a.Banco, l0)).Valor);
        Assert.Equal(3, await a.Sync.PendentesAsync()); // tudo marcado para reenvio

        await a.SincronizarOkAsync();
        Assert.Equal(95m, (await LancamentoAsync(c.Pc, l0)).Valor);
        Assert.NotNull(await LancamentoAsync(c.Pc, l1));
        Assert.NotNull(await LancamentoAsync(c.Pc, l2));
        Assert.Equal(95m, (await LancamentoAsync(a.Banco, l0)).Valor);
        await AssertConvergeAsync(c.Pc, a);
    }

    // ---------------------------------------------------------------- proteção do banco do PC

    [Fact]
    public async Task ServicoDoCelularNoPc_RecusaTudoENaoApagaNada()
    {
        await using var c = await Cenario.CriarAsync();
        var cat = await CategoriaDespesaAsync(c.Pc);
        await c.LancamentosPc.CriarAsync(Unico(cat, "Feira", 50m, Hoje));
        var svc = new ServicoSincronizacaoCelular(c.Pc.Fabrica, c.Pc.Relogio, c.RecorrenciasPc, c.Pc.Contexto);
        var r = new RespostaVinculo(Guid.NewGuid(), new byte[32], "Outra", "Zé");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.RegistrarVinculoAsync(r, Guid.NewGuid(), "Outra", Guid.NewGuid(), "x", descartarDadosLocais: true));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.RegistrarVinculoAsync(r, c.FamiliaId, "Outra", c.Ana, "x"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.SincronizarAsync(new TransporteMemoria(c.ServicoPc), CancellationToken.None));
        await using (var uow = await c.Pc.Fabrica.CriarAsync())
            await Assert.ThrowsAsync<InvalidOperationException>(() => uow.ApagarDadosSincronizaveisAsync());

        Assert.Single(await LancamentosAsync(c.Pc));
        await using (var uow = await c.Pc.Fabrica.CriarAsync())
        {
            Assert.NotEmpty(await uow.Categorias.TodasAsync());
            Assert.Equal(2, (await uow.Usuarios.TodosAsync()).Count);
            Assert.Equal("Casa Silva", await uow.Configuracoes.ObterAsync(FamiliaService.ChaveNome));
            Assert.Equal(c.FamiliaId.ToString(), await uow.Configuracoes.ObterAsync(FamiliaService.ChaveId));
        }
    }

    [Fact]
    public async Task ApagarDados_BancoComMarcasDoPc_RecusaMesmoComPapelCelular()
    {
        // Segunda barreira: papel configurado errado, mas o banco tem a chave da família (só o PC a guarda).
        await using var banco = await BancoTeste.CriarAsync(papel: PapelBanco.Celular);
        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            await uow.Configuracoes.DefinirAsync(FamiliaService.ChaveChave, Convert.ToBase64String(new byte[32]));
            uow.AplicandoRemoto = true;
            uow.Usuarios.Adicionar(new Usuario { Id = Guid.NewGuid(), Nome = "Ana" });
            await uow.SalvarAsync();
        }

        await using (var uow = await banco.Fabrica.CriarAsync())
            await Assert.ThrowsAsync<InvalidOperationException>(() => uow.ApagarDadosSincronizaveisAsync());
        await using (var uow = await banco.Fabrica.CriarAsync())
            Assert.Single(await uow.Usuarios.TodosAsync());
    }

    // ---------------------------------------------------------------- auxiliares

    private static async Task<Guid> RecorrenciaDeAsync(BancoTeste b, Guid lancamento) =>
        (await LancamentoAsync(b, lancamento)).RecorrenciaId!.Value;

    private static Guid Ocorrencia(Guid recorrencia, DateOnly vencimento) =>
        Domain.Regras.IdDeterministico.Ocorrencia(recorrencia, vencimento);
}
