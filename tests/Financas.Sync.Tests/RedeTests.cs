using System.Net;
using System.Net.Sockets;
using Financas.Application.Lancamentos;
using Financas.Application.Recorrencias;
using Financas.Application.Sincronizacao;
using Financas.Application.Tests.Infra;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Infrastructure;
using Financas.Sync.Contratos;
using Financas.Sync.Rede;
using Financas.Sync.Servidor;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Financas.Sync.Tests;

public sealed class ApkFalso(string? caminho, int? versao) : IFonteApk
{
    public string? Caminho { get; } = caminho;
    public int? VersionCode { get; } = versao;
}

/// <summary>Cenário com o servidor HTTP de verdade em 127.0.0.1, numa porta livre.</summary>
public sealed class ServidorTeste : IAsyncDisposable
{
    public static readonly byte[] BytesApk = [0x50, 0x4B, 3, 4, 1, 2, 3, 4, 5];

    public required Cenario Cenario { get; init; }
    public required ServidorSincronizacao Servidor { get; init; }
    public required Uri BaseUrl { get; init; }
    public required FamiliaService Familia { get; init; }

    public static async Task<ServidorTeste> CriarAsync(bool comApk = true, IFonteApk? apk = null, Action<Exception>? aoErro = null)
    {
        var c = await Cenario.CriarAsync();
        string? caminho = null;
        if (comApk)
        {
            // Pasta temporária própria do banco de teste (criada nova e apagada no fim).
            caminho = Path.Combine(c.Pc.Pasta, "CasaMetas.apk");
            await File.WriteAllBytesAsync(caminho, BytesApk);
        }
        var familia = new FamiliaService(c.Pc.Fabrica);
        var servidor = new ServidorSincronizacao(c.ServicoPc, c.Vinculo, familia, apk ?? new ApkFalso(caminho, 7), c.Pc.Relogio, aoErro);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await servidor.IniciarAsync(0, IPAddress.Loopback, cts.Token);
        return new ServidorTeste
        {
            Cenario = c,
            Servidor = servidor,
            BaseUrl = new Uri($"http://127.0.0.1:{servidor.Porta}"),
            Familia = familia
        };
    }

    public async Task<TransporteHttp> TransporteAsync(Celular cel)
    {
        var id = (await cel.Sync.ObterEstadoAsync()).DispositivoId!.Value;
        return new TransporteHttp(BaseUrl, id, Chaves.DerivarDispositivo(await Familia.ObterChaveAsync(), id));
    }

    public async ValueTask DisposeAsync()
    {
        await Servidor.PararAsync();
        await Cenario.DisposeAsync();
    }
}

public sealed class RedeTests : IDisposable
{
    private static readonly DateOnly Hoje = new(2026, 12, 1);

    private readonly CancellationTokenSource _limite = new(TimeSpan.FromSeconds(30));

    private CancellationToken Limite() => _limite.Token;

    public void Dispose() => _limite.Dispose();

    private static HttpClient Http() => new() { Timeout = TimeSpan.FromSeconds(15) };

    private static async Task<Guid> CategoriaDespesaAsync(BancoTeste b)
    {
        await using var uow = await b.Fabrica.CriarAsync();
        return (await uow.Categorias.TodasAsync()).First(c => c.Tipo == TipoLancamento.Despesa && c.Ativa).Id;
    }

    private static NovoLancamento Unico(Guid categoria, string descricao, decimal valor) =>
        new(TipoLancamento.Despesa, descricao, valor, categoria, Hoje.AddDays(3), TipoRepeticao.Unico);

    /// <summary>POST cru; <paramref name="protocolo"/> null omite o cabeçalho de versão.</summary>
    private async Task<HttpResponseMessage> PostAsync(
        HttpClient http, Uri url, string cabecalho, string valor, byte[] corpo, string? protocolo = "1")
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(corpo) };
        req.Headers.Add(cabecalho, valor);
        if (protocolo is not null) req.Headers.Add(Protocolo.CabecalhoVersao, protocolo);
        return await http.SendAsync(req, Limite());
    }

    /// <summary>Kestrel em loopback que responde sempre o mesmo status e corpo (simula um PC de outra versão).</summary>
    private static async Task<WebApplication> PcFalsoAsync(int status, string corpo)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(o => o.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        app.Run(async ctx =>
        {
            ctx.Response.StatusCode = status;
            await ctx.Response.WriteAsync(corpo);
        });
        await app.StartAsync();
        return app;
    }

    private static Uri Endereco(WebApplication app) => new(app.Urls.First());

    // ---------------------------------------------------------------- versão do protocolo

    [Theory]
    [InlineData("/sync", "0")]
    [InlineData("/sync", "2")]
    [InlineData("/vincular", "0")]
    [InlineData("/vincular", "2")]
    public async Task ProtocoloDiferente_426AntesDeDecifrar(string rota, string versaoCelular)
    {
        await using var s = await ServidorTeste.CriarAsync();
        s.Cenario.Vinculo.AbrirJanela(s.Cenario.Ana);
        var cabecalho = rota == "/sync" ? TransporteHttp.CabecalhoDispositivo : ClienteVinculo.CabecalhoFamilia;
        var valor = rota == "/sync" ? Guid.NewGuid().ToString() : s.Cenario.FamiliaId.ToString();

        using var http = Http();
        // Corpo que nem decifra: a versão é conferida antes.
        using var r = await PostAsync(http, new Uri(s.BaseUrl, rota), cabecalho, valor, [1, 2, 3], versaoCelular);
        Assert.Equal((HttpStatusCode)426, r.StatusCode);
        using var json = System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        Assert.Equal(Protocolo.Versao, json.RootElement.GetProperty("versaoPc").GetInt32());
    }

    [Theory]
    [InlineData("/sync", null)]
    [InlineData("/sync", "um")]
    [InlineData("/vincular", null)]
    [InlineData("/vincular", "1.0")]
    public async Task ProtocoloAusenteOuInvalido_400(string rota, string? versao)
    {
        await using var s = await ServidorTeste.CriarAsync();
        s.Cenario.Vinculo.AbrirJanela(s.Cenario.Ana);
        var cabecalho = rota == "/sync" ? TransporteHttp.CabecalhoDispositivo : ClienteVinculo.CabecalhoFamilia;
        var valor = rota == "/sync" ? Guid.NewGuid().ToString() : s.Cenario.FamiliaId.ToString();

        using var http = Http();
        using var r = await PostAsync(http, new Uri(s.BaseUrl, rota), cabecalho, valor, [1, 2, 3], versao);
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Theory]
    [InlineData(2, "Atualize o app no celular.")]
    [InlineData(0, "Atualize o sistema no Windows.")]
    public async Task Cliente_Recebe426_MensagemConformeDirecao(int versaoPc, string mensagem)
    {
        await using var pc = await PcFalsoAsync(426, $"{{\"versaoPc\":{versaoPc}}}");
        var id = Guid.NewGuid();

        var ex1 = await Assert.ThrowsAsync<ErroSyncException>(() => new TransporteHttp(Endereco(pc), id, new byte[32])
            .SincronizarAsync(new PedidoSync(Protocolo.Versao, id, Guid.Empty, 0, DateTime.UtcNow, []), Limite()));
        Assert.Equal(new ErroSync("protocolo", mensagem), ex1.Erro);

        var convite = new Convite(Endereco(pc), Guid.NewGuid(), "Casa", Guid.NewGuid(), "codigo");
        var ex2 = await Assert.ThrowsAsync<ErroSyncException>(() => new ClienteVinculo().VincularAsync(convite, "Moto G", Limite()));
        Assert.Equal(new ErroSync("protocolo", mensagem), ex2.Erro);
    }

    // ---------------------------------------------------------------- erro inesperado no PC

    private sealed class ApkQuebrado : IFonteApk
    {
        public string? Caminho => throw new IOException("disco sumiu");
        public int? VersionCode => 7;
    }

    [Fact]
    public async Task ErroInesperado_500AvisaOHookEClienteNaoDizPcNaoEncontrado()
    {
        var erros = new List<Exception>();
        await using var s = await ServidorTeste.CriarAsync(apk: new ApkQuebrado(), aoErro: e => { lock (erros) erros.Add(e); });
        var c = s.Cenario;
        await using var cel = await c.NovoCelularAsync(c.Ana, sincronizar: false);

        var ex = await Assert.ThrowsAsync<ErroSyncException>(async () =>
            await (await s.TransporteAsync(cel)).SincronizarAsync(
                new PedidoSync(Protocolo.Versao, (await cel.Sync.ObterEstadoAsync()).DispositivoId!.Value, Guid.Empty, 0, DateTime.UtcNow, []),
                Limite()));
        Assert.Equal(new ErroSync("servidor", "Erro no computador. Tente de novo."), ex.Erro);
        Assert.IsType<IOException>(Assert.Single(erros));

        using var http = Http();
        using var r = await http.GetAsync(new Uri(s.BaseUrl, "/app"), Limite());
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.Equal(2, erros.Count);
    }

    [Fact]
    public async Task Cliente_Recebe500_ErroServidor()
    {
        await using var pc = await PcFalsoAsync(500, "");
        var convite = new Convite(Endereco(pc), Guid.NewGuid(), "Casa", Guid.NewGuid(), "codigo");
        var ex = await Assert.ThrowsAsync<ErroSyncException>(() => new ClienteVinculo().VincularAsync(convite, "Moto G", Limite()));
        Assert.Equal("servidor", ex.Erro.Codigo);
    }

    // ---------------------------------------------------------------- /sync

    [Fact]
    public async Task Sync_PorHttp_IdaEVolta()
    {
        await using var s = await ServidorTeste.CriarAsync();
        var c = s.Cenario;
        await using var cel = await c.NovoCelularAsync(c.Ana, sincronizar: false);
        var transporte = await s.TransporteAsync(cel);

        var r1 = await cel.Sync.SincronizarAsync(transporte, Limite());
        Assert.True(r1.Sucesso, r1.Erro);

        // Ida: do celular ao PC.
        var id = await cel.Lancamentos.CriarAsync(Unico(await CategoriaDespesaAsync(cel.Banco), "Feira", 87.35m));
        // Volta: do PC ao celular.
        var idPc = await c.LancamentosPc.CriarAsync(Unico(await CategoriaDespesaAsync(c.Pc), "Luz", 120m));

        var r2 = await cel.Sync.SincronizarAsync(transporte, Limite());
        Assert.True(r2.Sucesso, r2.Erro);
        Assert.Equal(0, await cel.Sync.PendentesAsync());
        await using (var uow = await c.Pc.Fabrica.CriarAsync())
            Assert.Equal(87.35m, (await uow.Lancamentos.ObterAsync(id))!.Valor);
        await using (var uow = await cel.Banco.Fabrica.CriarAsync())
            Assert.Equal("Luz", (await uow.Lancamentos.ObterAsync(idPc))!.Descricao);
    }

    [Fact]
    public async Task Sync_ChaveErrada_401()
    {
        await using var s = await ServidorTeste.CriarAsync();
        var id = Guid.NewGuid();
        var chaveErrada = new byte[32];
        var pedido = new PedidoSync(Protocolo.Versao, id, Guid.Empty, 0, DateTime.UtcNow, []);
        var corpo = Envelope.Cifrar(chaveErrada, TransporteHttp.Aad(id), System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(pedido));

        using var http = Http();
        using var resposta = await PostAsync(http, new Uri(s.BaseUrl, "/sync"), TransporteHttp.CabecalhoDispositivo, id.ToString(), corpo);
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
        Assert.Empty(await resposta.Content.ReadAsByteArrayAsync());

        // Pelo cliente: erro de sincronização, não "PC não encontrado" (e nunca "revogado").
        var ex = await Assert.ThrowsAsync<ErroSyncException>(() =>
            new TransporteHttp(s.BaseUrl, id, chaveErrada).SincronizarAsync(pedido, Limite()));
        Assert.Equal("invalido", ex.Erro.Codigo);
    }

    [Fact]
    public async Task Sync_DispositivoDesconhecido_409ComErroCifrado()
    {
        await using var s = await ServidorTeste.CriarAsync();
        var id = Guid.NewGuid(); // chave certa da família, mas o PC não conhece o aparelho
        var transporte = new TransporteHttp(s.BaseUrl, id, Chaves.DerivarDispositivo(await s.Familia.ObterChaveAsync(), id));

        var ex = await Assert.ThrowsAsync<ErroSyncException>(() =>
            transporte.SincronizarAsync(new PedidoSync(Protocolo.Versao, id, Guid.Empty, 0, DateTime.UtcNow, []), Limite()));
        Assert.Equal("revogado", ex.Erro.Codigo);
    }

    [Fact]
    public async Task Sync_PcDesligado_PcNaoEncontrado()
    {
        int porta;
        using (var l = new TcpListener(IPAddress.Loopback, 0)) { l.Start(); porta = ((IPEndPoint)l.LocalEndpoint).Port; }
        var id = Guid.NewGuid();
        var transporte = new TransporteHttp(new Uri($"http://127.0.0.1:{porta}"), id, new byte[32]);
        await Assert.ThrowsAsync<PcNaoEncontradoException>(() =>
            transporte.SincronizarAsync(new PedidoSync(Protocolo.Versao, id, Guid.Empty, 0, DateTime.UtcNow, []), Limite()));
    }

    [Fact]
    public async Task Sync_EnderecoQueNaoAtende_DesisteNaConexaoBemAntesDos15s()
    {
        // 192.0.2.1 (TEST-NET-1, RFC 5737) nunca responde: sem o limite de conexão, o celular esperaria os 15 s inteiros.
        var id = Guid.NewGuid();
        var transporte = new TransporteHttp(new Uri("http://192.0.2.1:47800/"), id, new byte[32]);
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAsync<PcNaoEncontradoException>(() =>
            transporte.SincronizarAsync(new PedidoSync(Protocolo.Versao, id, Guid.Empty, 0, DateTime.UtcNow, []), Limite()));
        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(8), $"Demorou {relogio.Elapsed}.");
    }

    [Fact]
    public async Task Cliente_Recebe400_ErroDePedidoNaoPcNaoEncontrado()
    {
        await using var pc = await PcFalsoAsync(400, "");
        var id = Guid.NewGuid();
        var ex1 = await Assert.ThrowsAsync<ErroSyncException>(() => new TransporteHttp(Endereco(pc), id, new byte[32])
            .SincronizarAsync(new PedidoSync(Protocolo.Versao, id, Guid.Empty, 0, DateTime.UtcNow, []), Limite()));
        Assert.Equal(new ErroSync("pedido", "Pedido inválido. Atualize o app e tente de novo."), ex1.Erro);

        var convite = new Convite(Endereco(pc), Guid.NewGuid(), "Casa", Guid.NewGuid(), "codigo");
        var ex2 = await Assert.ThrowsAsync<ErroSyncException>(() => new ClienteVinculo().VincularAsync(convite, "Moto G", Limite()));
        Assert.Equal("pedido", ex2.Erro.Codigo);
    }

    /// <summary>Kestrel que responde 200 com uma resposta cifrada pela chave certa, mas para outro pedido (repetição).</summary>
    private static async Task<WebApplication> PcRepetidorAsync(byte[] chave, Guid dispositivo, Func<byte[]> aad)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(o => o.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        app.Run(async ctx =>
        {
            var resposta = new RespostaSync(Guid.NewGuid(), 1, DateTime.UtcNow, [], null, null);
            var corpo = Envelope.Cifrar(chave, aad(), System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(resposta));
            ctx.Response.StatusCode = 200;
            await ctx.Response.Body.WriteAsync(corpo);
        });
        await app.StartAsync();
        return app;
    }

    [Fact]
    public async Task Sync_RespostaCifradaParaOutroPedido_ERecusadaPeloCelular()
    {
        var id = Guid.NewGuid();
        var chave = Chaves.DerivarDispositivo(new byte[32], id);
        var pedido = new PedidoSync(Protocolo.Versao, id, Guid.Empty, 0, DateTime.UtcNow, []);

        // Resposta gravada de outro pedido (outro nonce): mesma chave, não serve.
        await using (var pc = await PcRepetidorAsync(chave, id, () => TransporteHttp.AadResposta(id, Guid.NewGuid())))
            await Assert.ThrowsAsync<PcNaoEncontradoException>(() =>
                new TransporteHttp(Endereco(pc), id, chave).SincronizarAsync(pedido, Limite()));

        // Nem uma resposta cifrada só com o AAD do pedido (sem nonce).
        await using (var pc = await PcRepetidorAsync(chave, id, () => TransporteHttp.Aad(id)))
            await Assert.ThrowsAsync<PcNaoEncontradoException>(() =>
                new TransporteHttp(Endereco(pc), id, chave).SincronizarAsync(pedido, Limite()));
    }

    [Fact]
    public async Task Sync_PedidoSemNonce_400()
    {
        await using var s = await ServidorTeste.CriarAsync();
        var c = s.Cenario;
        await using var cel = await c.NovoCelularAsync(c.Ana, sincronizar: false);
        var id = (await cel.Sync.ObterEstadoAsync()).DispositivoId!.Value;
        var chave = Chaves.DerivarDispositivo(await s.Familia.ObterChaveAsync(), id);
        var pedido = new PedidoSync(Protocolo.Versao, id, Guid.Empty, 0, DateTime.UtcNow, []); // Nonce vazio
        var corpo = Envelope.Cifrar(chave, TransporteHttp.Aad(id), System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(pedido));

        using var http = Http();
        using var r = await PostAsync(http, new Uri(s.BaseUrl, "/sync"), TransporteHttp.CabecalhoDispositivo, id.ToString(), corpo);
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    // ---------------------------------------------------------------- /vincular

    [Fact]
    public async Task Vincular_PorHttp_DepoisSincroniza()
    {
        await using var s = await ServidorTeste.CriarAsync();
        var c = s.Cenario;
        await using var banco = await BancoTeste.CriarAsync(papel: PapelBanco.Celular);
        banco.Relogio.AgoraUtcFixo = c.Pc.Relogio.AgoraUtc;
        var syncCel = new ServicoSincronizacaoCelular(banco.Fabrica, banco.Relogio, new RecorrenciaService(banco.Fabrica, banco.Relogio), banco.Contexto);

        var vinculados = new List<Guid>();
        c.Vinculo.Vinculado += d => vinculados.Add(d.Id);
        var codigo = c.Vinculo.AbrirJanela(c.Bia);
        Assert.True(ConviteQr.TentarLer(ConviteQr.Montar("127.0.0.1", s.Servidor.Porta!.Value, c.FamiliaId, "Casa Silva", c.Bia, codigo), out var convite));

        var r = await new ClienteVinculo().VincularAsync(convite, "Moto G", Limite());
        Assert.Equal("Casa Silva", r.NomeFamilia);
        Assert.Equal("Bia", r.NomeUsuario);
        Assert.Equal([r.DispositivoId], vinculados);
        Assert.False(c.Vinculo.JanelaAberta);

        await syncCel.RegistrarVinculoAsync(r, convite.FamiliaId, r.NomeFamilia, convite.UsuarioId, convite.BaseUrl.Host);
        banco.Contexto.DispositivoId = r.DispositivoId;
        var resultado = await syncCel.SincronizarAsync(new TransporteHttp(convite.BaseUrl, r.DispositivoId, r.ChaveDispositivo), Limite());
        Assert.True(resultado.Sucesso, resultado.Erro);
        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Contains(await uow.Usuarios.TodosAsync(), u => u.Nome == "Bia");
    }

    [Fact]
    public async Task Vincular_JanelaFechada_404()
    {
        await using var s = await ServidorTeste.CriarAsync();
        var c = s.Cenario;
        var codigo = c.Vinculo.AbrirJanela(c.Ana);
        c.Vinculo.FecharJanela();
        var pedido = new PedidoVinculo(c.FamiliaId, c.Ana, "Moto G");
        var corpo = Envelope.Cifrar(Chaves.DerivarVinculo(codigo), ClienteVinculo.Aad, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(pedido));

        using var http = Http();
        using var resposta = await PostAsync(http, new Uri(s.BaseUrl, "/vincular"), ClienteVinculo.CabecalhoFamilia, c.FamiliaId.ToString(), corpo);
        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);

        // Janela aberta, mas pedido de outra família: também 404.
        var codigo2 = c.Vinculo.AbrirJanela(c.Ana);
        var corpo2 = Envelope.Cifrar(Chaves.DerivarVinculo(codigo2), ClienteVinculo.Aad,
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(pedido with { FamiliaId = Guid.NewGuid() }));
        using (var outra = await PostAsync(http, new Uri(s.BaseUrl, "/vincular"), ClienteVinculo.CabecalhoFamilia, Guid.NewGuid().ToString(), corpo2))
            Assert.Equal(HttpStatusCode.NotFound, outra.StatusCode);
        c.Vinculo.FecharJanela();

        var convite = new Convite(s.BaseUrl, c.FamiliaId, "Casa Silva", c.Ana, codigo);
        var ex = await Assert.ThrowsAsync<ErroSyncException>(() => new ClienteVinculo().VincularAsync(convite, "Moto G", Limite()));
        Assert.Equal("invalido", ex.Erro.Codigo);
    }

    [Fact]
    public async Task Vincular_CodigoErrado_401()
    {
        await using var s = await ServidorTeste.CriarAsync();
        var c = s.Cenario;
        c.Vinculo.AbrirJanela(c.Ana);
        var convite = new Convite(s.BaseUrl, c.FamiliaId, "Casa Silva", c.Ana, "codigo-errado");

        var corpo = Envelope.Cifrar(Chaves.DerivarVinculo("codigo-errado"), ClienteVinculo.Aad,
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new PedidoVinculo(c.FamiliaId, c.Ana, "Moto G")));
        using var http = Http();
        using (var resposta = await PostAsync(http, new Uri(s.BaseUrl, "/vincular"), ClienteVinculo.CabecalhoFamilia, c.FamiliaId.ToString(), corpo))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
            Assert.Empty(await resposta.Content.ReadAsByteArrayAsync());
        }

        var ex = await Assert.ThrowsAsync<ErroSyncException>(() => new ClienteVinculo().VincularAsync(convite, "Moto G", Limite()));
        Assert.Equal("invalido", ex.Erro.Codigo);
        Assert.True(c.Vinculo.JanelaAberta);
    }

    [Fact]
    public async Task Vincular_UsuarioDiferenteDaJanela_409ComErroCifrado()
    {
        await using var s = await ServidorTeste.CriarAsync();
        var c = s.Cenario;
        var codigo = c.Vinculo.AbrirJanela(c.Ana);
        var convite = new Convite(s.BaseUrl, c.FamiliaId, "Casa Silva", c.Bia, codigo);

        var ex = await Assert.ThrowsAsync<ErroSyncException>(() => new ClienteVinculo().VincularAsync(convite, "Moto G", Limite()));
        Assert.Equal("invalido", ex.Erro.Codigo);
        Assert.Equal("Usuário inválido para este vínculo.", ex.Erro.Mensagem);
    }

    // ---------------------------------------------------------------- /app

    [Fact]
    public async Task App_SemJanelaNemToken_404()
    {
        await using var s = await ServidorTeste.CriarAsync();
        using var http = Http();
        using (var r = await http.GetAsync(new Uri(s.BaseUrl, "/app"), Limite()))
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        using (var r = await http.GetAsync(new Uri(s.BaseUrl, "/app?t=inventado"), Limite()))
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task App_ComJanelaAberta_DevolveApk()
    {
        await using var s = await ServidorTeste.CriarAsync();
        s.Cenario.Vinculo.AbrirJanela(s.Cenario.Ana);
        using var http = Http();
        using (var r = await http.GetAsync(new Uri(s.BaseUrl, "/app"), Limite()))
        {
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal("application/vnd.android.package-archive", r.Content.Headers.ContentType!.MediaType);
            Assert.Equal("attachment; filename=CasaMetas.apk", string.Join(",", r.Content.Headers.GetValues("Content-Disposition")));
            Assert.Equal(ServidorTeste.BytesApk, await r.Content.ReadAsByteArrayAsync());
        }

        s.Cenario.Vinculo.FecharJanela();
        using (var r = await http.GetAsync(new Uri(s.BaseUrl, "/app"), Limite()))
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task App_SemApkInstalado_404MesmoComJanela()
    {
        await using var s = await ServidorTeste.CriarAsync(comApk: false);
        s.Cenario.Vinculo.AbrirJanela(s.Cenario.Ana);
        using var http = Http();
        using var r = await http.GetAsync(new Uri(s.BaseUrl, "/app"), Limite());
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task App_TokenExpirado_404()
    {
        await using var s = await ServidorTeste.CriarAsync();
        var c = s.Cenario;
        await using var cel = await c.NovoCelularAsync(c.Ana, sincronizar: false);
        var sync = await cel.Sync.SincronizarAsync(await s.TransporteAsync(cel), Limite());
        Assert.True(sync.Sucesso, sync.Erro);
        Assert.Equal(7, sync.VersaoAppDisponivel);
        Assert.False(string.IsNullOrEmpty(sync.TokenDownloadApp));
        var url = new Uri(s.BaseUrl, "/app?t=" + Uri.EscapeDataString(sync.TokenDownloadApp!));

        using var http = Http();
        c.Pc.Relogio.AgoraUtcFixo = c.Pc.Relogio.AgoraUtc.AddMinutes(9);
        using (var r = await http.GetAsync(url, Limite()))
        {
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal(ServidorTeste.BytesApk, await r.Content.ReadAsByteArrayAsync());
        }

        c.Pc.Relogio.AgoraUtcFixo = c.Pc.Relogio.AgoraUtc.AddMinutes(1).AddSeconds(1); // 10 min e 1 s depois
        using (var r = await http.GetAsync(url, Limite()))
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    // ---------------------------------------------------------------- descoberta UDP

    private static int PortaUdpLivre()
    {
        using var u = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)u.Client.LocalEndPoint!).Port;
    }

    private static (Task Execucao, int Porta) Responder(Guid familia, int portaTcp, CancellationToken ct)
    {
        var porta = PortaUdpLivre();
        return (new RespondedorDescoberta(familia, portaTcp).ExecutarAsync(porta, IPAddress.Loopback, ct), porta);
    }

    [Fact]
    public async Task Descoberta_EncontraPc()
    {
        var familia = Guid.NewGuid();
        using var parar = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var (execucao, porta) = Responder(familia, 47800, parar.Token);

        var uri = await new ClienteDescoberta(new IPEndPoint(IPAddress.Loopback, porta))
            .ProcurarAsync(familia, TimeSpan.FromSeconds(5), Limite());

        Assert.Equal(new Uri("http://127.0.0.1:47800/"), uri);
        parar.Cancel();
        await execucao;
    }

    [Fact]
    public async Task Descoberta_IgnoraOutraFamilia()
    {
        var minha = Guid.NewGuid();
        using var parar = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var (outraExec, outraPorta) = Responder(Guid.NewGuid(), 1111, parar.Token);

        // Só a outra família responde: nada encontrado no tempo de espera.
        var nada = await new ClienteDescoberta(new IPEndPoint(IPAddress.Loopback, outraPorta))
            .ProcurarAsync(minha, TimeSpan.FromSeconds(1), Limite());
        Assert.Null(nada);

        // As duas respondem: fica só com a certa.
        var (minhaExec, minhaPorta) = Responder(minha, 2222, parar.Token);
        var uri = await new ClienteDescoberta(new IPEndPoint(IPAddress.Loopback, outraPorta), new IPEndPoint(IPAddress.Loopback, minhaPorta))
            .ProcurarAsync(minha, TimeSpan.FromSeconds(5), Limite());
        Assert.Equal(new Uri("http://127.0.0.1:2222/"), uri);

        parar.Cancel();
        await Task.WhenAll(outraExec, minhaExec);
    }

    [Fact]
    public async Task Descoberta_PortaOcupada_LancaNaChamada()
    {
        using var parar = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var (execucao, porta) = Responder(Guid.NewGuid(), 47800, parar.Token);

        // A falha vem na própria chamada, não escondida dentro da Task devolvida.
        Assert.Throws<SocketException>(() => { _ = new RespondedorDescoberta(Guid.NewGuid(), 47800).ExecutarAsync(porta, IPAddress.Loopback, parar.Token); });

        parar.Cancel();
        await execucao;
    }
}
