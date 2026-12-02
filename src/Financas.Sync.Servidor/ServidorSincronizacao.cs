using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Financas.Application;
using Financas.Application.Sincronizacao;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Sync.Contratos;
using Financas.Sync.Rede;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Financas.Sync.Servidor;

/// <summary>
/// Servidor HTTP embutido no PC (spec §8.3/§8.4), só com Kestrel e roteamento:
/// <c>POST /sync</c> (cifrado com a chave do dispositivo; a resposta amarra o nonce do pedido no AAD),<c>POST /vincular</c> (cifrado com a chave do código, só
/// com a janela de vínculo aberta) e <c>GET /app</c> (APK, só com a janela aberta ou com token de download válido).
/// Os dois POST conferem antes de tudo o cabeçalho em claro <c>X-Protocolo</c>: ausente ou inválido → 400; versão
/// diferente → 426 com <c>{"versaoPc":N}</c> em claro. Exceção inesperada → 500 vazio e <paramref name="aoErro"/>.
/// </summary>
/// <param name="aoErro">Chamado (na thread do servidor) com toda exceção inesperada de uma requisição.</param>
public sealed class ServidorSincronizacao(
    ServicoSincronizacaoPc sync, VinculoService vinculo, FamiliaService familia, IFonteApk apk, IRelogio relogio,
    Action<Exception>? aoErro = null)
    : IAsyncDisposable
{
    public static readonly TimeSpan ValidadeToken = TimeSpan.FromMinutes(10);
    private const string TipoApk = "application/vnd.android.package-archive";

    private readonly Dictionary<string, DateTime> _tokens = new(StringComparer.Ordinal);
    private WebApplication? _app;

    /// <summary>Porta em uso depois de <see cref="IniciarAsync(int, CancellationToken)"/> (útil com porta 0).</summary>
    public int? Porta { get; private set; }

    /// <summary>Escuta em todas as interfaces. Porta ocupada → exceção (quem chama decide o aviso).</summary>
    public Task IniciarAsync(int porta, CancellationToken ct) => IniciarAsync(porta, IPAddress.Any, ct);

    public async Task IniciarAsync(int porta, IPAddress endereco, CancellationToken ct)
    {
        if (_app is not null) throw new InvalidOperationException("O servidor já está em execução.");

        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(o =>
        {
            o.AddServerHeader = false;
            o.Listen(endereco, porta);
        });
        builder.Services.AddRoutingCore();

        var app = builder.Build();
        app.MapPost(TransporteHttp.Rota, Protegido(ComVersao(SincronizarAsync)));
        app.MapPost(ClienteVinculo.Rota, Protegido(ComVersao(VincularAsync)));
        app.MapGet("/app", Protegido(EntregarApkAsync));

        try
        {
            await app.StartAsync(ct);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
        _app = app;
        Porta = new Uri(app.Urls.First()).Port;
    }

    public async Task PararAsync()
    {
        if (Interlocked.Exchange(ref _app, null) is not { } app) return;
        Porta = null;
        await app.StopAsync();
        await app.DisposeAsync();
    }

    public ValueTask DisposeAsync() => new(PararAsync());

    // ---------------------------------------------------------------- filtros

    /// <summary>Exceção inesperada → 500 sem corpo (se ainda der) e aviso a <c>aoErro</c>. Cancelamento do cliente não conta.</summary>
    private RequestDelegate Protegido(RequestDelegate rota) => async ctx =>
    {
        try
        {
            await rota(ctx);
        }
        catch (Exception ex) when (!ctx.RequestAborted.IsCancellationRequested)
        {
            aoErro?.Invoke(ex);
            if (ctx.Response.HasStarted) return;
            ctx.Response.Clear();
            ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
        }
    };

    /// <summary>Versão do protocolo em claro, conferida antes de qualquer decifragem.</summary>
    private static RequestDelegate ComVersao(RequestDelegate rota) => async ctx =>
    {
        if (!int.TryParse(ctx.Request.Headers[Protocolo.CabecalhoVersao], NumberStyles.None, CultureInfo.InvariantCulture, out var versao))
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        if (versao != Protocolo.Versao)
        {
            var corpo = JsonSerializer.SerializeToUtf8Bytes(new { versaoPc = Protocolo.Versao });
            ctx.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
            ctx.Response.ContentType = "application/json";
            ctx.Response.ContentLength = corpo.Length;
            await ctx.Response.Body.WriteAsync(corpo, ctx.RequestAborted);
            return;
        }
        await rota(ctx);
    };

    // ---------------------------------------------------------------- POST /sync

    private async Task SincronizarAsync(HttpContext ctx)
    {
        if (!Guid.TryParse(ctx.Request.Headers[TransporteHttp.CabecalhoDispositivo], out var id)
            || await ChaveFamiliaAsync() is not { } chaveFamilia)
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var chave = Chaves.DerivarDispositivo(chaveFamilia, id);
        var aad = TransporteHttp.Aad(id);
        var (ok, pedido) = await LerAsync<PedidoSync>(ctx, chave, aad);
        if (!ok) return;
        if (pedido is null || pedido.DispositivoId != id || pedido.Alteracoes is null || pedido.Nonce == Guid.Empty)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        // A resposta só decifra para este pedido (o nonce dele vai no AAD): não dá para repetir uma resposta antiga.
        var aadResposta = TransporteHttp.AadResposta(id, pedido.Nonce);
        RespostaSync resposta;
        try
        {
            resposta = await sync.ProcessarAsync(pedido);
        }
        catch (ErroSyncException ex)
        {
            await EscreverAsync(ctx, StatusCodes.Status409Conflict, chave, aadResposta, ex.Erro);
            return;
        }
        await EscreverAsync(ctx, StatusCodes.Status200OK, chave, aadResposta, OferecerApp(resposta));
    }

    /// <summary>Com APK disponível, informa a versão e um token de download que vale <see cref="ValidadeToken"/>.</summary>
    private RespostaSync OferecerApp(RespostaSync r)
    {
        if (CaminhoApk() is null || apk.VersionCode is not { } versao) return r;
        var token = Chaves.NovoCodigoVinculo();
        var agora = relogio.AgoraUtc;
        lock (_tokens)
        {
            foreach (var vencido in _tokens.Where(t => t.Value <= agora).Select(t => t.Key).ToList())
                _tokens.Remove(vencido);
            _tokens[token] = agora + ValidadeToken;
        }
        return r with { VersaoAppDisponivel = versao, TokenDownloadApp = token };
    }

    // ---------------------------------------------------------------- POST /vincular

    private async Task VincularAsync(HttpContext ctx)
    {
        // Janela fechada, ou pedido de outra família: este PC não está aguardando esse vínculo.
        if (vinculo.CodigoAtual is not { } codigo
            || !Guid.TryParse(ctx.Request.Headers[ClienteVinculo.CabecalhoFamilia], out var familiaPedido)
            || await FamiliaIdAsync() != familiaPedido)
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var chave = Chaves.DerivarVinculo(codigo);
        var aad = ClienteVinculo.Aad;
        var (ok, pedido) = await LerAsync<PedidoVinculo>(ctx, chave, aad);
        if (!ok) return;
        if (pedido is null)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        RespostaVinculo resposta;
        try
        {
            resposta = await vinculo.ConcluirAsync(codigo, pedido);
        }
        catch (ErroSyncException ex)
        {
            await EscreverAsync(ctx, StatusCodes.Status409Conflict, chave, aad, ex.Erro);
            return;
        }
        await EscreverAsync(ctx, StatusCodes.Status200OK, chave, aad, resposta);
    }

    // ---------------------------------------------------------------- GET /app

    private async Task EntregarApkAsync(HttpContext ctx)
    {
        if (CaminhoApk() is not { } caminho || !(vinculo.JanelaAberta || TokenValido(ctx.Request.Query["t"])))
        {
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        ctx.Response.ContentType = TipoApk;
        ctx.Response.Headers.ContentDisposition = "attachment; filename=CasaMetas.apk";
        ctx.Response.ContentLength = new FileInfo(caminho).Length;
        await ctx.Response.SendFileAsync(caminho, ctx.RequestAborted);
    }

    private bool TokenValido(string? token)
    {
        if (string.IsNullOrEmpty(token)) return false;
        lock (_tokens)
            return _tokens.TryGetValue(token, out var validade) && relogio.AgoraUtc < validade;
    }

    private string? CaminhoApk() => apk.Caminho is { } c && File.Exists(c) ? c : null;

    // ---------------------------------------------------------------- comum

    private async Task<byte[]?> ChaveFamiliaAsync()
    {
        try { return await familia.ObterChaveAsync(); }
        catch (RegraNegocioException) { return null; } // família ainda não configurada
    }

    private async Task<Guid?> FamiliaIdAsync()
    {
        try { return (await familia.ObterAsync()).Id; }
        catch (RegraNegocioException) { return null; }
    }

    /// <summary>Decifra o corpo. Falha de decifragem → 401 sem corpo; JSON inválido → 400. <c>ok</c> falso já respondeu.</summary>
    private static async Task<(bool Ok, T? Valor)> LerAsync<T>(HttpContext ctx, byte[] chave, byte[] aad)
    {
        using var corpo = new MemoryStream();
        await ctx.Request.Body.CopyToAsync(corpo, ctx.RequestAborted);
        byte[] texto;
        try
        {
            texto = Envelope.Decifrar(chave, aad, corpo.ToArray());
        }
        catch (CryptographicException)
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return (false, default);
        }
        try
        {
            return (true, JsonSerializer.Deserialize<T>(texto));
        }
        catch (JsonException)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return (false, default);
        }
    }

    private static async Task EscreverAsync<T>(HttpContext ctx, int status, byte[] chave, byte[] aad, T valor)
    {
        var corpo = Envelope.Cifrar(chave, aad, JsonSerializer.SerializeToUtf8Bytes(valor));
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/octet-stream";
        ctx.Response.ContentLength = corpo.Length;
        await ctx.Response.Body.WriteAsync(corpo, ctx.RequestAborted);
    }
}
