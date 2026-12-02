using Financas.Application.Lancamentos;
using Financas.Application.Sincronizacao;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Sync.Contratos;

namespace Financas.Sync.Tests;

/// <summary>Sincronização em segundo plano e sem bloqueio da tela (spec §14).</summary>
public class SegundoPlanoTests
{
    private static readonly Guid Dispositivo = Guid.NewGuid();
    private static readonly Guid Familia = Guid.NewGuid();

    private static EstadoSincronizacao Estado(bool vinculado = true, bool revogado = false, DateTime? ultima = null) =>
        new(vinculado ? Dispositivo : null, vinculado ? Familia : null, "Casa", Guid.NewGuid(), null, null, 0, ultima, revogado);

    private static async Task VincularAsync(AppCelular app, Cenario c)
    {
        var analise = await app.Sincronizador.AnalisarAsync(ConviteQr.Montar(
            Cenario.Endereco, Protocolo.PortaTcp, c.FamiliaId, "Casa", c.Ana, c.Vinculo.AbrirJanela(c.Ana)));
        var r = await app.Sincronizador.VincularAsync(analise.Convite!, "Moto G", false, CancellationToken.None);
        Assert.True(r.Sync.Sucesso, r.Sync.Erro);
    }

    private static async Task<Guid> CategoriaAsync(Application.Tests.Infra.BancoTeste b)
    {
        await using var uow = await b.Fabrica.CriarAsync();
        return (await uow.Categorias.TodasAsync()).First(x => x.Tipo == TipoLancamento.Despesa).Id;
    }

    [Theory]
    [InlineData(OrigemSincronizacao.Manual, true)]
    [InlineData(OrigemSincronizacao.Automatica, false)]
    [InlineData(OrigemSincronizacao.SegundoPlano, false)]
    public void So_o_botao_bloqueia_a_tela(OrigemSincronizacao origem, bool bloqueia) =>
        Assert.Equal(bloqueia, PoliticaSincronizacao.BloqueiaTela(origem));

    [Theory]
    [InlineData(true, false, true, true, true)]
    [InlineData(true, false, false, true, false)]   // vinculado, fora do Wi-Fi: agenda, mas esta rodada não tenta a rede
    [InlineData(true, true, true, false, false)]    // desvinculado pelo PC
    [InlineData(false, false, true, false, false)]  // nunca vinculado
    public void Agenda_e_sincroniza_so_com_vinculo_ativo_e_wifi(bool vinculado, bool revogado, bool wifi, bool agenda, bool sincroniza)
    {
        var estado = Estado(vinculado, revogado);
        Assert.Equal(agenda, PoliticaSincronizacao.DeveAgendar(estado));
        Assert.Equal(sincroniza, PoliticaSincronizacao.DeveSincronizarEmSegundoPlano(estado, wifi));
    }

    [Fact]
    public void So_uma_sincronizacao_em_segundo_plano_que_deu_certo_atualiza_as_telas()
    {
        Assert.False(PoliticaSincronizacao.AtualizaTelas(null));
        Assert.False(PoliticaSincronizacao.AtualizaTelas(new ResultadoCelular(
            new ResultadoSync(false, null, false, null, null, ServicoSincronizacaoCelular.MensagemPcNaoEncontrado), null)));
        Assert.True(PoliticaSincronizacao.AtualizaTelas(new ResultadoCelular(
            new ResultadoSync(true, DateTime.UtcNow, false, null, null, null), new Uri("http://192.168.0.10:47800/"))));
    }

    [Fact]
    public void Barra_mostra_sincronizando_com_a_ultima_sincronizacao_embaixo()
    {
        var agora = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var falha = new ResultadoCelular(new ResultadoSync(false, agora.AddHours(-1), false, null, null, "Erro"), null);

        var barra = BarraStatus.Montar(Estado(ultima: agora.AddHours(-2)), falha, 0, 1, agora, TimeZoneInfo.Utc, sincronizando: true);
        Assert.Equal("Sincronizando…", barra.Texto);
        Assert.Equal("Última sinc.: hoje 11:00", barra.Detalhe);
        Assert.Equal(AcaoBarra.Nenhuma, barra.Acao);
        Assert.False(barra.SomenteLeitura);

        barra = BarraStatus.Montar(Estado(), null, 0, 1, agora, TimeZoneInfo.Utc, sincronizando: true);
        Assert.Equal(("Sincronizando…", "Ainda não sincronizado"), (barra.Texto, barra.Detalhe));

        // Desvinculado e sem vínculo continuam somente leitura (a sincronização nem chega à rede).
        Assert.Equal(BarraStatus.TextoSemVinculo,
            BarraStatus.Montar(Estado(vinculado: false), null, 0, 1, agora, TimeZoneInfo.Utc, sincronizando: true).Texto);
        Assert.True(BarraStatus.Montar(Estado(revogado: true), null, 0, 1, agora, TimeZoneInfo.Utc, sincronizando: true).SomenteLeitura);
    }

    [Fact]
    public async Task Sem_vinculo_o_segundo_plano_nao_faz_nada()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        var mudancas = 0;
        app.Sincronizador.SincronizandoMudou += (_, _) => Interlocked.Increment(ref mudancas);

        Assert.Null(await app.Sincronizador.SincronizarEmSegundoPlanoAsync());
        Assert.Equal(0, app.Rede.Descobertas);
        Assert.Empty(app.Rede.Transportes);
        Assert.Equal(0, mudancas);
    }

    [Fact]
    public async Task Desvinculado_ou_sem_wifi_o_segundo_plano_nao_toca_na_rede()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c);
        var (descobertas, transportes) = (app.Rede.Descobertas, app.Rede.Transportes.Count);

        app.Conectividade.TemRedeLocal = false;
        Assert.Null(await app.Sincronizador.SincronizarEmSegundoPlanoAsync());

        app.Conectividade.TemRedeLocal = true;
        await using (var uow = await app.Banco.Fabrica.CriarAsync())
        {
            await uow.Configuracoes.DefinirAsync(EstadoSincronizacao.ChaveRevogado, "true");
            await uow.SalvarAsync();
        }
        Assert.Null(await app.Sincronizador.SincronizarEmSegundoPlanoAsync());

        Assert.Equal(descobertas, app.Rede.Descobertas);
        Assert.Equal(transportes, app.Rede.Transportes.Count);
    }

    [Fact]
    public async Task Vinculado_no_wifi_o_segundo_plano_envia_e_recebe()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c);
        var id = await app.Lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Feira", 10m, await CategoriaAsync(app.Banco), new DateOnly(2026, 12, 10), TipoRepeticao.Unico));
        var doPc = await c.LancamentosPc.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Luz", 90m, await CategoriaAsync(c.Pc), new DateOnly(2026, 12, 15), TipoRepeticao.Unico));

        var r = await app.Sincronizador.SincronizarEmSegundoPlanoAsync();

        Assert.NotNull(r);
        Assert.True(r.Sync.Sucesso, r.Sync.Erro);
        await using (var uow = await c.Pc.Fabrica.CriarAsync())
            Assert.NotNull(await uow.Lancamentos.ObterIncluindoExcluidosAsync(id));
        await using (var uow = await app.Banco.Fabrica.CriarAsync())
            Assert.NotNull(await uow.Lancamentos.ObterIncluindoExcluidosAsync(doPc));
    }

    [Fact]
    public async Task Segundo_plano_durante_uma_sincronizacao_do_app_recebe_o_mesmo_resultado()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c);
        var descobertas = app.Rede.Descobertas;

        app.Rede.Segurar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var doApp = app.Sincronizador.SincronizarAsync();
        var emSegundoPlano = app.Sincronizador.SincronizarEmSegundoPlanoAsync();
        // O segundo plano lê o estado fora desta thread; espera (com limite) até ele receber a sincronização do app.
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (app.Sincronizador.ChamadasCompartilhadas == 0)
        {
            Assert.True(DateTime.UtcNow < limite, "O segundo plano não se juntou à sincronização em andamento.");
            Assert.False(emSegundoPlano.IsCompleted, "O segundo plano terminou sem esperar a sincronização do app.");
            await Task.Delay(10);
        }
        app.Rede.Segurar.SetResult();

        Assert.Same(await doApp, await emSegundoPlano);
        Assert.Equal(descobertas + 1, app.Rede.Descobertas);
        Assert.Equal(1, app.Sincronizador.ChamadasCompartilhadas);

        // O app e o WorkManager registram o mesmo resultado: só o primeiro atualiza a barra e recarrega as telas.
        var ultimo = new UltimoResultado();
        Assert.True(ultimo.Registrar(await doApp));
        Assert.False(ultimo.Registrar((await emSegundoPlano)!));
        Assert.Same(await doApp, ultimo.Valor);
    }

    [Fact]
    public async Task Falha_inesperada_no_segundo_plano_vai_para_o_log_e_nao_lanca()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        var erros = new List<Exception>();
        app.Sincronizador.AoErro = erros.Add;
        await app.Banco.DisposeAsync(); // apaga o banco: ler o estado falha

        Assert.Null(await app.Sincronizador.SincronizarEmSegundoPlanoAsync());
        Assert.Single(erros);
    }

    [Fact]
    public void Ultimo_resultado_ignora_so_a_mesma_sincronizacao_registrada_de_novo()
    {
        var sync = new ResultadoSync(true, DateTime.UtcNow, false, null, null, null);
        var a = new ResultadoCelular(sync, null);
        var igualMasOutra = new ResultadoCelular(sync, null); // outra sincronização com o mesmo conteúdo
        var ultimo = new UltimoResultado();

        Assert.Null(ultimo.Valor);
        Assert.True(ultimo.Registrar(a));
        Assert.False(ultimo.Registrar(a));
        Assert.True(ultimo.Registrar(igualMasOutra));
        Assert.True(ultimo.Registrar(a));
        Assert.Same(a, ultimo.Valor);
    }

    [Fact]
    public async Task Execucao_unica_compartilha_a_execucao_e_tenta_de_novo_so_depois_de_falha()
    {
        var execucoes = 0;
        var falhar = true;
        var liberar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unica = new ExecucaoUnica(async () =>
        {
            Interlocked.Increment(ref execucoes);
            await liberar.Task;
            if (falhar) throw new InvalidOperationException("banco");
        });

        var a = unica.GarantirAsync(); // app abrindo
        var b = unica.GarantirAsync(); // WorkManager ao mesmo tempo
        Assert.Same(a, b);
        liberar.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => a);
        Assert.Equal(1, execucoes);

        falhar = false;
        await unica.GarantirAsync(); // depois da falha: tenta de novo
        await unica.GarantirAsync(); // depois do sucesso: não repete
        Assert.Equal(2, execucoes);
    }
}
