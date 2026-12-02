namespace Financas.Sync.Contratos;

public record Convite(Uri BaseUrl, Guid FamiliaId, string NomeFamilia, Guid UsuarioId, string Codigo);

/// <summary>URL do QR: http://{host}:{porta}/app#v=1&amp;f=..&amp;n=..&amp;u=..&amp;c=.. (segredo só no fragmento).</summary>
public static class ConviteQr
{
    public static string Montar(string host, int porta, Guid familiaId, string nomeFamilia, Guid usuarioId, string codigo) =>
        $"http://{host}:{porta}/app#v={Protocolo.Versao}&f={familiaId}&n={Uri.EscapeDataString(nomeFamilia)}&u={usuarioId}&c={Uri.EscapeDataString(codigo)}";

    public static bool TentarLer(string url, out Convite convite)
    {
        convite = null!;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp || uri.AbsolutePath != "/app") return false;

        var campos = new Dictionary<string, string>();
        foreach (var par in uri.Fragment.TrimStart('#').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = par.IndexOf('=');
            if (i <= 0) return false;
            campos[par[..i]] = Uri.UnescapeDataString(par[(i + 1)..]);
        }

        if (!campos.TryGetValue("v", out var v) || v != Protocolo.Versao.ToString()) return false;
        if (!campos.TryGetValue("f", out var f) || !Guid.TryParse(f, out var familia)) return false;
        if (!campos.TryGetValue("u", out var u) || !Guid.TryParse(u, out var usuario)) return false;
        if (!campos.TryGetValue("n", out var nome)) return false;
        if (!campos.TryGetValue("c", out var codigo) || codigo.Length == 0) return false;

        convite = new Convite(new Uri(uri.GetLeftPart(UriPartial.Authority)), familia, nome, usuario, codigo);
        return true;
    }
}
