using Financas.Application;
using Financas.Application.Lancamentos;
using Financas.Application.Recorrencias;
using Financas.Application.Sincronizacao;
using Financas.Application.Sincronizacao.Celular;
using Financas.Application.Tests.Infra;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Sync.Contratos;
using Financas.Sync.Rede;

namespace Financas.Sync.Tests;

/// <summary>Rede falsa: vínculo e sincronização vão direto ao PC do cenário; a descoberta é controlada pelo teste.</summary>
public sealed class RedeFalsa(Cenario cenario) : IRedeCelular
{
    public Uri? Descoberto { get; set; }
    /// <summary>Se definido, a descoberta só termina quando o teste completar.</summary>
    public TaskCompletionSource? Segurar { get; set; }
    public int Descobertas { get; private set; }
    public int Vinculos { get; private set; }
    public List<Uri> Transportes { get; } = [];
    /// <summary>Falha inesperada (não de rede) no transporte, para testar que nada vaza como exceção.</summary>
    public Exception? ErroTransporte { get; set; }
    public Exception? ErroVinculo { get; set; }
    /// <summary>Endereços que "não respondem".</summary>
    public HashSet<Uri> Mudos { get; } = [];
    /// <summary>Endereços que respondem 401 (PC que não conhece a chave deste celular).</summary>
    public HashSet<Uri> Recusam { get; } = [];
    public TransporteMemoria Transporte { get; } = new(cenario.ServicoPc);

    public async Task<Uri?> ProcurarPcAsync(Guid familiaId, TimeSpan espera, CancellationToken ct)
    {
        Descobertas++;
        Assert.Equal(SincronizadorCelular.EsperaDescoberta, espera);
        if (Segurar is { } s) await s.Task;
        return familiaId == cenario.FamiliaId ? Descoberto : null;
    }

    public ITransporteSincronizacao CriarTransporte(Uri pc, Guid dispositivoId, byte[] chave)
    {
        Transportes.Add(pc);
        if (ErroTransporte is { } erro) return new TransporteComErro(erro);
        if (Recusam.Contains(pc))
            return new TransporteComErro(new ErroSyncException(new ErroSync("invalido", TransporteHttp.MensagemNaoReconhecido)));
        return Mudos.Contains(pc) ? new TransporteComErro(new PcNaoEncontradoException("mudo")) : Transporte;
    }

    public Task<RespostaVinculo> VincularAsync(Convite convite, string nomeAparelho, CancellationToken ct)
    {
        Vinculos++;
        if (ErroVinculo is { } erro) throw erro;
        return cenario.Vinculo.ConcluirAsync(convite.Codigo, new PedidoVinculo(convite.FamiliaId, convite.UsuarioId, nomeAparelho));
    }
}

public sealed class CofreMemoria : ICofreChaves
{
    public byte[]? Chave { get; set; }
    public Task<byte[]?> LerAsync() => Task.FromResult(Chave);
    public Exception? ErroGravar { get; set; }
    /// <summary>Executado antes de gravar (o próprio gancho se desliga se quiser rodar uma vez só).</summary>
    public Func<Task>? AntesDeGravar { get; set; }
    public async Task GravarAsync(byte[] chave)
    {
        if (ErroGravar is { } erro) throw erro;
        if (AntesDeGravar is { } antes) await antes();
        Chave = chave;
    }
}

public sealed class ConectividadeFalsa : IConectividade
{
    public bool TemRedeLocal { get; set; } = true;
}

public sealed class DispositivoTeste(BancoTeste banco) : IDispositivoLocal
{
    public void Definir(Guid? dispositivoId) => banco.Contexto.DispositivoId = dispositivoId;
}

/// <summary>Celular montado como no app: SincronizadorCelular sobre o banco do celular.</summary>
public sealed class AppCelular : IAsyncDisposable
{
    public required BancoTeste Banco { get; init; }
    public required ServicoSincronizacaoCelular Servico { get; init; }
    public required SincronizadorCelular Sincronizador { get; init; }
    public required UsuarioVinculado Usuario { get; init; }
    public required CofreMemoria Cofre { get; init; }
    public required RedeFalsa Rede { get; set; }
    public required ConectividadeFalsa Conectividade { get; init; }
    public LancamentoService Lancamentos => new(Banco.Fabrica, Banco.Relogio, Usuario);

    public static async Task<AppCelular> CriarAsync(Cenario c, BancoTeste? banco = null)
    {
        banco ??= await BancoTeste.CriarAsync(papel: PapelBanco.Celular);
        var servico = new ServicoSincronizacaoCelular(banco.Fabrica, banco.Relogio, new RecorrenciaService(banco.Fabrica, banco.Relogio), banco.Contexto);
        var usuario = new UsuarioVinculado();
        var cofre = new CofreMemoria();
        var conectividade = new ConectividadeFalsa();
        AppCelular app = null!;
        app = new AppCelular
        {
            Banco = banco, Servico = servico, Usuario = usuario, Cofre = cofre, Rede = new RedeFalsa(c), Conectividade = conectividade,
            Sincronizador = new SincronizadorCelular(
                servico, new RedeIndireta(() => app.Rede), cofre, banco.Fabrica, new DispositivoTeste(banco), usuario, conectividade)
        };
        return app;
    }

    /// <summary>Permite trocar a rede falsa (outro PC) sem recriar o sincronizador.</summary>
    private sealed class RedeIndireta(Func<RedeFalsa> rede) : IRedeCelular
    {
        public Task<Uri?> ProcurarPcAsync(Guid f, TimeSpan e, CancellationToken ct) => rede().ProcurarPcAsync(f, e, ct);
        public ITransporteSincronizacao CriarTransporte(Uri pc, Guid d, byte[] k) => rede().CriarTransporte(pc, d, k);
        public Task<RespostaVinculo> VincularAsync(Convite c, string n, CancellationToken ct) => rede().VincularAsync(c, n, ct);
    }

    public ValueTask DisposeAsync() => Banco.DisposeAsync();
}

public class SincronizadorCelularTests
{
    private static readonly Uri EnderecoQr = new("http://192.168.0.10:47800/");

    private static Convite Convite(Cenario c, Guid usuario)
    {
        var codigo = c.Vinculo.AbrirJanela(usuario);
        var url = ConviteQr.Montar("192.168.0.10", Protocolo.PortaTcp, c.FamiliaId, "Casa Silva", usuario, codigo);
        Assert.True(ConviteQr.TentarLer(url, out var convite));
        return convite;
    }

    private static async Task<ResultadoCelular> VincularAsync(AppCelular app, Cenario c, Guid usuario, bool descartar = false)
    {
        var analise = await app.Sincronizador.AnalisarAsync(ConviteQr.Montar(
            "192.168.0.10", Protocolo.PortaTcp, c.FamiliaId, "Casa", usuario, c.Vinculo.AbrirJanela(usuario)));
        Assert.NotEqual(SituacaoConvite.Invalido, analise.Situacao);
        return await app.Sincronizador.VincularAsync(analise.Convite!, "Moto G", descartar, CancellationToken.None);
    }

    private static async Task<Guid> CategoriaAsync(BancoTeste b)
    {
        await using var uow = await b.Fabrica.CriarAsync();
        return (await uow.Categorias.TodasAsync()).First(x => x.Tipo == TipoLancamento.Despesa).Id;
    }

    private static NovoLancamento Novo(Guid categoria, string descricao) =>
        new(TipoLancamento.Despesa, descricao, 10m, categoria, new DateOnly(2026, 12, 10), TipoRepeticao.Unico);

    private static async Task<List<Lancamento>> LancamentosAsync(BancoTeste b)
    {
        await using var uow = await b.Fabrica.CriarAsync();
        return await uow.Lancamentos.AlteradosDesdeAsync(-1);
    }

    [Fact]
    public async Task Vincular_grava_chave_carimba_com_o_dispositivo_e_lanca_como_o_usuario_do_convite()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);

        var r = await VincularAsync(app, c, c.Bia);

        Assert.True(r.Sync.Sucesso, r.Sync.Erro);
        var estado = await app.Servico.ObterEstadoAsync();
        Assert.Equal(estado.DispositivoId, app.Banco.Contexto.DispositivoId);
        Assert.NotNull(app.Cofre.Chave);
        Assert.Equal(c.Bia, app.Usuario.UsuarioId);
        Assert.Equal(EnderecoQr.ToString(), estado.Endereco);
        await using (var uow = await app.Banco.Fabrica.CriarAsync())
            Assert.Equal(c.Bia.ToString(), await uow.Configuracoes.ObterAsync(UsuarioAtualService.Chave));

        // Lançamento feito no celular: carimbado com este dispositivo, em nome da Bia, e chega ao PC.
        var id = await app.Lancamentos.CriarAsync(Novo(await CategoriaAsync(app.Banco), "Feira"));
        var local = (await LancamentosAsync(app.Banco)).Single(l => l.Id == id);
        Assert.Equal(estado.DispositivoId, local.AlteradoPorDispositivo);
        Assert.Equal(c.Bia, local.UsuarioId);
        Assert.True((await app.Sincronizador.SincronizarAsync()).Sync.Sucesso);
        Assert.Contains(await LancamentosAsync(c.Pc), l => l.Id == id && l.UsuarioId == c.Bia);
    }

    [Fact]
    public async Task Carregar_define_dispositivo_e_usuario_a_partir_do_estado_salvo()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Bia);
        var dispositivo = app.Banco.Contexto.DispositivoId;

        // "Reabrir o app": contexto e usuário vazios, mesmo banco.
        app.Banco.Contexto.DispositivoId = null;
        var reaberto = new UsuarioVinculado();
        var sinc = new SincronizadorCelular(app.Servico, app.Rede, app.Cofre, app.Banco.Fabrica, new DispositivoTeste(app.Banco), reaberto, app.Conectividade);
        await sinc.CarregarAsync();

        Assert.Equal(dispositivo, app.Banco.Contexto.DispositivoId);
        Assert.Equal(c.Bia, reaberto.UsuarioId);
    }

    [Fact]
    public async Task Chamadas_simultaneas_compartilham_uma_unica_sincronizacao()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        var antes = app.Rede.Descobertas;
        var transportes = app.Rede.Transporte.Chamadas;
        var mudancas = new List<bool>();
        app.Sincronizador.SincronizandoMudou += (_, v) => { lock (mudancas) mudancas.Add(v); };

        app.Rede.Segurar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var a = app.Sincronizador.SincronizarAsync();   // ao abrir
        var b = app.Sincronizador.SincronizarAsync();   // OnResume
        var d = app.Sincronizador.SincronizarAsync();   // botão ⟳
        Assert.Same(a, b);
        Assert.Same(a, d);
        app.Rede.Segurar.SetResult();
        await Task.WhenAll(a, b, d);

        Assert.Equal(antes + 1, app.Rede.Descobertas);
        Assert.Equal(transportes + 1, app.Rede.Transporte.Chamadas);
        Assert.Equal([true, false], mudancas);
        Assert.False(app.Sincronizador.Sincronizando);

        app.Rede.Segurar = null;
        var depois = app.Sincronizador.SincronizarAsync();
        Assert.NotSame(a, depois);
        Assert.True((await depois).Sync.Sucesso);
        Assert.Equal(antes + 2, app.Rede.Descobertas);
    }

    [Fact]
    public async Task Sem_resposta_da_descoberta_usa_o_ultimo_endereco_e_guarda_o_descoberto_so_se_der_certo()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);

        app.Rede.Descoberto = null;
        var r = await app.Sincronizador.SincronizarAsync();
        Assert.True(r.Sync.Sucesso);
        Assert.Equal(EnderecoQr, r.Pc);

        // PC mudou de IP: a descoberta acha o novo, que passa a ser o endereço guardado.
        var novo = new Uri("http://192.168.0.77:47800/");
        app.Rede.Descoberto = novo;
        r = await app.Sincronizador.SincronizarAsync();
        Assert.Equal(novo, r.Pc);
        Assert.Equal(novo.ToString(), (await app.Servico.ObterEstadoAsync()).Endereco);

        // Descoberto não responde: tenta o guardado; o guardado continua o mesmo.
        var falso = new Uri("http://192.168.0.99:47800/");
        app.Rede.Descoberto = falso;
        app.Rede.Mudos.Add(falso);
        r = await app.Sincronizador.SincronizarAsync();
        Assert.True(r.Sync.Sucesso);
        Assert.Equal(novo, r.Pc);
        Assert.Equal([falso, novo], app.Rede.Transportes.TakeLast(2));
    }

    [Fact]
    public async Task Pc_nao_encontrado_mostra_a_mensagem_e_a_ultima_sincronizacao()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        app.Rede.Descoberto = null;
        app.Rede.Mudos.Add(EnderecoQr);

        var r = await app.Sincronizador.SincronizarAsync();

        Assert.False(r.Sync.Sucesso);
        Assert.Equal(ServicoSincronizacaoCelular.MensagemPcNaoEncontrado, r.Sync.Erro);
        var barra = BarraStatus.Montar(await app.Servico.ObterEstadoAsync(), r, 0, 1, app.Banco.Relogio.AgoraUtc, TimeZoneInfo.Utc);
        Assert.Equal("Computador não encontrado — confira se está no Wi-Fi de casa e o sistema aberto", barra.Texto);
        Assert.Equal("Última sinc.: hoje 12:00", barra.Detalhe);
        Assert.Equal(AcaoBarra.Nenhuma, barra.Acao);
        Assert.False(barra.SomenteLeitura);
    }

    [Fact]
    public async Task Desvinculado_nao_procura_o_pc_e_fica_somente_leitura_com_as_pendencias()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        await new DispositivoService(c.Pc.Fabrica).RevogarAsync(app.Banco.Contexto.DispositivoId!.Value);
        await app.Lancamentos.CriarAsync(Novo(await CategoriaAsync(app.Banco), "Pão"));
        await app.Lancamentos.CriarAsync(Novo(await CategoriaAsync(app.Banco), "Leite"));

        var r = await app.Sincronizador.SincronizarAsync(); // o PC recusa: celular fica revogado
        Assert.Equal(ServicoSincronizacaoCelular.MensagemDesvinculado, r.Sync.Erro);
        var descobertas = app.Rede.Descobertas;
        r = await app.Sincronizador.SincronizarAsync();
        Assert.Equal(descobertas, app.Rede.Descobertas); // nem tenta a rede

        var barra = BarraStatus.Montar(await app.Servico.ObterEstadoAsync(), r, await app.Servico.PendentesAsync(), 1,
            app.Banco.Relogio.AgoraUtc, TimeZoneInfo.Utc);
        Assert.Equal("Celular desvinculado — somente leitura · 2 alterações não enviadas", barra.Texto);
        Assert.Equal(AcaoBarra.VincularDeNovo, barra.Acao);
        Assert.True(barra.SomenteLeitura);
    }

    [Fact]
    public async Task Vincular_de_novo_a_mesma_familia_envia_as_pendencias()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        var antigo = app.Banco.Contexto.DispositivoId!.Value;
        await new DispositivoService(c.Pc.Fabrica).RevogarAsync(antigo);
        var id = await app.Lancamentos.CriarAsync(Novo(await CategoriaAsync(app.Banco), "Gás"));
        await app.Sincronizador.SincronizarAsync();

        var analise = await app.Sincronizador.AnalisarAsync(ConviteQr.Montar(
            "192.168.0.10", Protocolo.PortaTcp, c.FamiliaId, "Casa", c.Ana, c.Vinculo.AbrirJanela(c.Ana)));
        Assert.Equal(SituacaoConvite.Valido, analise.Situacao);
        var r = await app.Sincronizador.VincularAsync(analise.Convite!, "Moto G", false, CancellationToken.None);

        Assert.True(r.Sync.Sucesso, r.Sync.Erro);
        Assert.NotEqual(antigo, app.Banco.Contexto.DispositivoId);
        Assert.Contains(await LancamentosAsync(c.Pc), l => l.Id == id);
        Assert.Equal(0, await app.Servico.PendentesAsync());
    }

    [Fact]
    public async Task Vincular_a_outra_familia_exige_confirmacao_e_passa_a_lancar_como_o_novo_usuario()
    {
        await using var c1 = await Cenario.CriarAsync();
        await using var c2 = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c1);
        await VincularAsync(app, c1, c1.Ana);
        var pendente = await app.Lancamentos.CriarAsync(Novo(await CategoriaAsync(app.Banco), "Só da família 1"));

        app.Rede = new RedeFalsa(c2);
        var analise = await app.Sincronizador.AnalisarAsync(ConviteQr.Montar(
            "192.168.0.20", Protocolo.PortaTcp, c2.FamiliaId, "Casa Souza", c2.Bia, c2.Vinculo.AbrirJanela(c2.Bia)));
        Assert.Equal(SituacaoConvite.OutraFamilia, analise.Situacao);
        Assert.Equal("Casa Silva", analise.FamiliaAtual);
        Assert.Equal(1, analise.Pendentes);
        Assert.Equal("Este celular tem os dados da família \"Casa Silva\". Vincular à família \"Casa Souza\" apaga deste celular " +
                     "todos os lançamentos e regras, inclusive 1 alteração que não chegou ao computador. Isso não pode ser desfeito.",
            analise.TextoConfirmacao);

        // Sem confirmar: recusa antes de gastar o código no PC.
        await Assert.ThrowsAsync<RegraNegocioException>(() =>
            app.Sincronizador.VincularAsync(analise.Convite!, "Moto G", false, CancellationToken.None));
        Assert.Equal(0, app.Rede.Vinculos);

        var r = await app.Sincronizador.VincularAsync(analise.Convite!, "Moto G", true, CancellationToken.None);

        Assert.True(r.Sync.Sucesso, r.Sync.Erro);
        Assert.Equal(c2.Bia, app.Usuario.UsuarioId);
        Assert.DoesNotContain(await LancamentosAsync(app.Banco), l => l.Id == pendente);
        Assert.DoesNotContain(await LancamentosAsync(c2.Pc), l => l.Id == pendente);
        await using var uow = await app.Banco.Fabrica.CriarAsync();
        Assert.Equal(c2.Bia.ToString(), await uow.Configuracoes.ObterAsync(UsuarioAtualService.Chave));
        Assert.Equal(c2.Bia, (await uow.Usuarios.TodosAsync()).Single(u => u.Nome == "Bia").Id);
    }

    [Fact]
    public async Task Sem_wifi_nao_procura_o_pc_e_mostra_pc_nao_encontrado_na_hora()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        var descobertas = app.Rede.Descobertas;
        var transportes = app.Rede.Transportes.Count;
        app.Conectividade.TemRedeLocal = false;

        var r = await app.Sincronizador.SincronizarAsync();

        Assert.False(r.Sync.Sucesso);
        Assert.Equal(ServicoSincronizacaoCelular.MensagemPcNaoEncontrado, r.Sync.Erro);
        Assert.Equal(descobertas, app.Rede.Descobertas);
        Assert.Equal(transportes, app.Rede.Transportes.Count);
        Assert.NotNull(r.Sync.UltimaSincronizacao);

        app.Conectividade.TemRedeLocal = true;
        Assert.True((await app.Sincronizador.SincronizarAsync()).Sync.Sucesso);
    }

    [Fact]
    public async Task Pc_descoberto_que_recusa_a_chave_nao_impede_o_endereco_guardado()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        var intruso = new Uri("http://192.168.0.66:47800/");
        app.Rede.Descoberto = intruso;
        app.Rede.Recusam.Add(intruso);

        var r = await app.Sincronizador.SincronizarAsync();

        Assert.True(r.Sync.Sucesso, r.Sync.Erro);
        Assert.Equal(EnderecoQr, r.Pc);
        Assert.Equal([intruso, EnderecoQr], app.Rede.Transportes.TakeLast(2));
        Assert.Equal(EnderecoQr.ToString(), (await app.Servico.ObterEstadoAsync()).Endereco);
    }

    [Fact]
    public async Task Recusa_da_chave_so_pede_novo_vinculo_quando_nenhum_candidato_aceita()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        var descoberto = new Uri("http://192.168.0.66:47800/");
        app.Rede.Descoberto = descoberto;

        // O descoberto (da família) recusa e o guardado não responde: pede novo vínculo.
        app.Rede.Recusam.Add(descoberto);
        app.Rede.Mudos.Add(EnderecoQr);
        var r = await app.Sincronizador.SincronizarAsync();
        Assert.Equal(TransporteHttp.MensagemNaoReconhecido, r.Sync.Erro);
        Assert.Equal([descoberto, EnderecoQr], app.Rede.Transportes.TakeLast(2));
        Assert.Equal(AcaoBarra.VincularDeNovo,
            BarraStatus.Montar(await app.Servico.ObterEstadoAsync(), r, 0, 1, app.Banco.Relogio.AgoraUtc, TimeZoneInfo.Utc).Acao);

        // Os dois recusam: idem, e o celular não vira "desvinculado".
        app.Rede.Mudos.Clear();
        app.Rede.Recusam.Add(EnderecoQr);
        r = await app.Sincronizador.SincronizarAsync();
        Assert.Equal(TransporteHttp.MensagemNaoReconhecido, r.Sync.Erro);
        Assert.Equal([descoberto, EnderecoQr], app.Rede.Transportes.TakeLast(2));
        Assert.False((await app.Servico.ObterEstadoAsync()).Revogado);
    }

    [Fact]
    public async Task Sem_chave_no_cofre_pede_para_vincular_de_novo()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        app.Cofre.Chave = null; // ex.: dados do app restaurados de backup sem o armazenamento seguro

        var r = await app.Sincronizador.SincronizarAsync();

        Assert.Equal(TransporteHttp.MensagemNaoReconhecido, r.Sync.Erro);
        var barra = BarraStatus.Montar(await app.Servico.ObterEstadoAsync(), r, 0, 1, app.Banco.Relogio.AgoraUtc, TimeZoneInfo.Utc);
        Assert.Equal(AcaoBarra.VincularDeNovo, barra.Acao);
    }

    [Fact]
    public async Task Falha_inesperada_na_sincronizacao_vira_mensagem_generica_e_vai_para_o_log()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        var log = new List<Exception>();
        app.Sincronizador.AoErro = log.Add;
        app.Rede.ErroTransporte = new InvalidOperationException("detalhe interno");

        var r = await app.Sincronizador.SincronizarAsync();

        Assert.False(r.Sync.Sucesso);
        Assert.Equal(SincronizadorCelular.MensagemErroInesperado, r.Sync.Erro);
        Assert.NotNull(r.Sync.UltimaSincronizacao); // a barra continua mostrando a última que deu certo
        Assert.Equal("detalhe interno", Assert.Single(log).Message);
        Assert.False(app.Sincronizador.Sincronizando);

        app.Rede.ErroTransporte = null; // a próxima volta a funcionar (a trava foi liberada)
        Assert.True((await app.Sincronizador.SincronizarAsync()).Sync.Sucesso);
    }

    [Fact]
    public async Task Sincronizacao_nao_roda_na_thread_de_quem_chama()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        var chamador = Environment.CurrentManagedThreadId;
        int? threadEstado = null;
        app.Sincronizador.SincronizandoMudou += (_, ativo) => { if (ativo) threadEstado = Environment.CurrentManagedThreadId; };

        // Antes, a leitura do banco e a descoberta rodavam na thread de quem chamou (a UI) até o primeiro await de
        // verdade. Agora quem chama fica livre: mesmo bloqueada aqui, outra thread faz todo o trabalho.
        var t = app.Sincronizador.SincronizarAsync();
#pragma warning disable xUnit1031 // bloquear é o objetivo: provar que o trabalho não depende desta thread
        Assert.True(t.Wait(TimeSpan.FromSeconds(30)));
        Assert.True(t.Result.Sync.Sucesso);
#pragma warning restore xUnit1031
        Assert.NotNull(threadEstado);
        Assert.NotEqual(chamador, threadEstado);
    }

    [Fact]
    public async Task Falha_inesperada_no_vinculo_vira_mensagem_e_nao_lanca()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        var log = new List<Exception>();
        app.Sincronizador.AoErro = log.Add;
        app.Rede.ErroVinculo = new IOException("socket estranho");

        var r = await app.Sincronizador.TentarVincularAsync(Convite(c, c.Ana), "Moto G", false);

        Assert.False(r.Sucesso);
        Assert.Equal(SincronizadorCelular.MensagemErroInesperado, r.Erro);
        Assert.Single(log);
    }

    [Fact]
    public async Task Erros_conhecidos_do_vinculo_mostram_a_propria_mensagem()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);

        app.Rede.ErroVinculo = new PcNaoEncontradoException("x");
        Assert.Equal(ServicoSincronizacaoCelular.MensagemPcNaoEncontrado, (await app.Sincronizador.TentarVincularAsync(Convite(c, c.Ana), "M", false)).Erro);

        app.Rede.ErroVinculo = null; // código errado: mensagem do próprio PC
        var errado = Convite(c, c.Ana) with { Codigo = "nao-e-o-codigo" };
        Assert.Contains("Código de vínculo inválido", (await app.Sincronizador.TentarVincularAsync(errado, "M", false)).Erro);

        var ok = await app.Sincronizador.TentarVincularAsync(Convite(c, c.Ana), "M", false);
        Assert.True(ok.Sucesso, ok.Erro);
        Assert.True(ok.Resultado!.Sync.Sucesso);
    }

    [Fact]
    public async Task Falha_ao_gravar_a_chave_nao_deixa_o_celular_vinculado_sem_chave()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        app.Cofre.ErroGravar = new InvalidOperationException("keystore");

        var r = await app.Sincronizador.TentarVincularAsync(Convite(c, c.Ana), "Moto G", false);

        Assert.Equal(SincronizadorCelular.MensagemErroInesperado, r.Erro);
        Assert.False((await app.Servico.ObterEstadoAsync()).Vinculado);
        Assert.Null(app.Banco.Contexto.DispositivoId);
    }

    [Fact]
    public async Task Falha_ao_gravar_o_estado_devolve_a_chave_anterior()
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        await VincularAsync(app, c, c.Ana);
        var chaveAntiga = app.Cofre.Chave;
        var dispositivoAntigo = (await app.Servico.ObterEstadoAsync()).DispositivoId;

        // Entre gravar a chave nova e gravar o estado, o banco passa a dizer "outra família": RegistrarVinculoAsync
        // recusa (sem descarte) — uma falha real depois de a chave nova já estar no cofre.
        app.Cofre.AntesDeGravar = async () =>
        {
            app.Cofre.AntesDeGravar = null;
            await using var uow = await app.Banco.Fabrica.CriarAsync();
            await uow.Configuracoes.DefinirAsync(EstadoSincronizacao.ChaveFamiliaId, Guid.NewGuid().ToString());
            await uow.SalvarAsync();
        };
        var r = await app.Sincronizador.TentarVincularAsync(Convite(c, c.Ana), "M", false);

        Assert.False(r.Sucesso);
        Assert.Equal(chaveAntiga, app.Cofre.Chave);
        Assert.Equal(dispositivoAntigo, (await app.Servico.ObterEstadoAsync()).DispositivoId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://exemplo.com")]
    [InlineData("http://192.168.0.10:47800/app#v=1&f=x")]
    public async Task Qr_que_nao_e_convite_e_invalido(string texto)
    {
        await using var c = await Cenario.CriarAsync();
        await using var app = await AppCelular.CriarAsync(c);
        Assert.Equal(SituacaoConvite.Invalido, (await app.Sincronizador.AnalisarAsync(texto)).Situacao);
    }

    [Theory]
    [InlineData("http://192.168.0.10:47800/", "http://192.168.0.10:47800/")]
    [InlineData("http://192.168.0.10:47800/app", "http://192.168.0.10:47800/")]
    [InlineData("192.168.0.10", "http://192.168.0.10:47800/")]
    [InlineData("", null)]
    [InlineData("não é endereço", null)]
    public void LerEndereco_aceita_url_base_ou_host(string texto, string? esperado) =>
        Assert.Equal(esperado, SincronizadorCelular.LerEndereco(texto)?.ToString());
}

public class BarraStatusTests
{
    private static readonly DateTime Agora = new(2026, 12, 1, 22, 42, 0, DateTimeKind.Utc); // 19:42 em Brasília
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "BRT", "BRT");
    private static readonly Uri Pc = new("http://192.168.0.10:47800/");

    private static EstadoSincronizacao Estado(DateTime? ultima = null, bool revogado = false, bool vinculado = true) =>
        new(vinculado ? Guid.NewGuid() : null, vinculado ? Guid.NewGuid() : null, "Casa", Guid.NewGuid(), Pc.ToString(),
            Guid.NewGuid(), 10, ultima, revogado);

    private static ResultadoCelular Ok(bool relogio = false, int? versao = null, string? token = null, int naoAceitas = 0) =>
        new(new ResultadoSync(true, Agora, relogio, versao, token, null) { NaoAceitas = naoAceitas }, Pc);

    [Theory]
    [InlineData(1, "1 alteração não aceita pelo computador")]
    [InlineData(3, "3 alterações não aceitas pelo computador")]
    public void Alteracoes_que_continuam_pendentes_depois_do_sucesso_aparecem_no_detalhe(int n, string texto)
    {
        var b = BarraStatus.Montar(Estado(Agora), Ok(naoAceitas: n), 0, 1, Agora, Brasilia);
        Assert.Equal("Última sinc.: hoje 19:42", b.Texto);
        Assert.Equal(texto, b.Detalhe);
        Assert.False(b.SomenteLeitura);

        var ambos = BarraStatus.Montar(Estado(Agora), Ok(relogio: true, naoAceitas: n), 0, 1, Agora, Brasilia);
        Assert.Equal(BarraStatus.TextoRelogio + " · " + texto, ambos.Detalhe);
        Assert.Null(BarraStatus.Montar(Estado(Agora), Ok(), 0, 1, Agora, Brasilia).Detalhe);
    }

    [Fact]
    public void Sucesso_mostra_a_hora_local_de_hoje()
    {
        var b = BarraStatus.Montar(Estado(Agora), Ok(), 0, 1, Agora, Brasilia);
        Assert.Equal("Última sinc.: hoje 19:42", b.Texto);
        Assert.Null(b.Detalhe);
        Assert.Equal(AcaoBarra.Nenhuma, b.Acao);
    }

    [Fact]
    public void Antes_da_primeira_tentativa_mostra_o_estado_salvo()
    {
        Assert.Equal("Última sinc.: ontem 19:42", BarraStatus.Montar(Estado(Agora.AddDays(-1)), null, 0, 1, Agora, Brasilia).Texto);
        Assert.Equal("Última sinc.: 28/11/2026 19:42", BarraStatus.Montar(Estado(Agora.AddDays(-3)), null, 0, 1, Agora, Brasilia).Texto);
        Assert.Equal(BarraStatus.TextoNunca, BarraStatus.Montar(Estado(), null, 0, 1, Agora, Brasilia).Texto);
    }

    [Fact]
    public void Dia_e_o_do_fuso_do_aparelho()
    {
        // 01:00 UTC do dia 2 ainda é dia 1 (22:00) em Brasília.
        var agora = new DateTime(2026, 12, 2, 1, 0, 0, DateTimeKind.Utc);
        Assert.Equal("hoje 19:42", BarraStatus.Quando(Agora, agora, Brasilia));
        Assert.Equal("ontem 22:42", BarraStatus.Quando(Agora, agora, TimeZoneInfo.Utc));
    }

    [Fact]
    public void Relogio_diferente_vira_aviso()
    {
        var b = BarraStatus.Montar(Estado(Agora), Ok(relogio: true), 0, 1, Agora, Brasilia);
        Assert.Equal("Relógio do celular diferente do computador", b.Detalhe);
        Assert.Equal(AcaoBarra.Nenhuma, b.Acao);
    }

    [Fact]
    public void Versao_mais_nova_oferece_baixar_do_pc_com_o_token()
    {
        var b = BarraStatus.Montar(Estado(Agora), Ok(versao: 2, token: "abc-_1"), 0, 1, Agora, Brasilia);
        Assert.Equal("Nova versão disponível", b.Detalhe);
        Assert.Equal(AcaoBarra.Baixar, b.Acao);
        Assert.Equal("http://192.168.0.10:47800/app?t=abc-_1", b.Download!.ToString());

        var ambos = BarraStatus.Montar(Estado(Agora), Ok(relogio: true, versao: 2, token: "t"), 0, 1, Agora, Brasilia);
        Assert.Equal("Relógio do celular diferente do computador · Nova versão disponível", ambos.Detalhe);
    }

    [Theory]
    [InlineData(1, "t")]   // mesma versão
    [InlineData(null, null)]
    [InlineData(2, null)]  // sem token
    public void Sem_versao_mais_nova_nao_oferece_baixar(int? versao, string? token)
    {
        var b = BarraStatus.Montar(Estado(Agora), Ok(versao: versao, token: token), 0, 1, Agora, Brasilia);
        Assert.Equal(AcaoBarra.Nenhuma, b.Acao);
        Assert.Null(b.Download);
    }

    [Fact]
    public void Erro_do_pc_aparece_na_barra()
    {
        var r = new ResultadoCelular(new ResultadoSync(false, null, false, null, null, Protocolo.MensagemAtualizeApp), null);
        var b = BarraStatus.Montar(Estado(), r, 0, 1, Agora, Brasilia);
        Assert.Equal("Atualize o app no celular.", b.Texto);
        Assert.Equal(BarraStatus.TextoNunca, b.Detalhe);
        Assert.False(b.SomenteLeitura);
    }

    [Theory]
    [InlineData(0, "Celular desvinculado — somente leitura · 0 alterações não enviadas")]
    [InlineData(1, "Celular desvinculado — somente leitura · 1 alteração não enviada")]
    [InlineData(3, "Celular desvinculado — somente leitura · 3 alterações não enviadas")]
    public void Desvinculado_conta_as_pendencias(int pendentes, string texto)
    {
        var b = BarraStatus.Montar(Estado(Agora, revogado: true), null, pendentes, 1, Agora, Brasilia);
        Assert.Equal(texto, b.Texto);
        Assert.True(b.SomenteLeitura);
        Assert.Equal(AcaoBarra.VincularDeNovo, b.Acao);
    }

    [Fact]
    public void Sem_vinculo_e_somente_leitura()
    {
        var b = BarraStatus.Montar(Estado(vinculado: false), null, 0, 1, Agora, Brasilia);
        Assert.True(b.SomenteLeitura);
        Assert.Equal(AcaoBarra.VincularDeNovo, b.Acao);
    }
}
