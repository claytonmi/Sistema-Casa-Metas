using System.Globalization;
using Financas.Sync.Rede;

namespace Financas.Application.Sincronizacao.Celular;

public enum AcaoBarra { Nenhuma, VincularDeNovo, Baixar }

/// <summary>
/// Barra de status do celular. <paramref name="Detalhe"/> é uma segunda linha opcional (avisos ou a última
/// sincronização quando esta falhou); <paramref name="Download"/> vem com <see cref="AcaoBarra.Baixar"/>.
/// <paramref name="SomenteLeitura"/>: telas de lançamento não podem gravar (desvinculado ou sem vínculo).
/// </summary>
public sealed record BarraStatus(string Texto, string? Detalhe, AcaoBarra Acao, Uri? Download, bool SomenteLeitura)
{
    public const string TextoRelogio = "Relógio do celular diferente do computador";
    public const string TextoNovaVersao = "Nova versão disponível";
    public const string TextoNunca = "Ainda não sincronizado";
    public const string TextoSemVinculo = "Celular não vinculado";
    public const string TextoSincronizando = "Sincronizando…";

    private static readonly CultureInfo PtBr = new("pt-BR");

    /// <param name="ultimo">Resultado da última tentativa nesta execução do app (null: nenhuma ainda).</param>
    /// <param name="versaoApp">Código de versão (versionCode) deste app.</param>
    /// <param name="sincronizando">
    /// Há uma sincronização em andamento (ao abrir, ao voltar ou em segundo plano, que não bloqueiam a tela): a barra
    /// mostra <see cref="TextoSincronizando"/> e, na segunda linha, a última sincronização.
    /// </param>
    public static BarraStatus Montar(
        EstadoSincronizacao estado, ResultadoCelular? ultimo, int pendentes, int versaoApp, DateTime agoraUtc, TimeZoneInfo fuso,
        bool sincronizando = false)
    {
        ArgumentNullException.ThrowIfNull(estado);
        if (!estado.Vinculado) return new BarraStatus(TextoSemVinculo, null, AcaoBarra.VincularDeNovo, null, true);
        if (estado.Revogado)
            return new BarraStatus($"Celular desvinculado — somente leitura · {Alteracoes(pendentes)}", null, AcaoBarra.VincularDeNovo, null, true);

        var quando = (ultimo?.Sync.UltimaSincronizacao ?? estado.Ultima) is { } u ? "Última sinc.: " + Quando(u, agoraUtc, fuso) : TextoNunca;
        if (sincronizando) return new BarraStatus(TextoSincronizando, quando, AcaoBarra.Nenhuma, null, false);
        if (ultimo is null) return new BarraStatus(quando, null, AcaoBarra.Nenhuma, null, false);

        var s = ultimo.Sync;
        if (!s.Sucesso)
        {
            var revincular = s.Erro == TransporteHttp.MensagemNaoReconhecido;
            return new BarraStatus(s.Erro ?? "Não foi possível sincronizar.", quando,
                revincular ? AcaoBarra.VincularDeNovo : AcaoBarra.Nenhuma, null, false);
        }

        var avisos = new List<string>();
        if (s.AvisoRelogio) avisos.Add(TextoRelogio);
        if (s.NaoAceitas > 0) avisos.Add(NaoAceitas(s.NaoAceitas));
        Uri? download = null;
        if (s.VersaoAppDisponivel > versaoApp && !string.IsNullOrEmpty(s.TokenDownloadApp) && ultimo.Pc is { } pc)
        {
            avisos.Add(TextoNovaVersao);
            download = new Uri(pc, "/app?t=" + Uri.EscapeDataString(s.TokenDownloadApp));
        }
        return new BarraStatus(quando, avisos.Count > 0 ? string.Join(" · ", avisos) : null,
            download is null ? AcaoBarra.Nenhuma : AcaoBarra.Baixar, download, false);
    }

    /// <summary>"hoje 19:42", "ontem 08:05" ou "28/11/2026 19:42", no fuso do aparelho.</summary>
    public static string Quando(DateTime utc, DateTime agoraUtc, TimeZoneInfo fuso)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), fuso);
        var hoje = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc), fuso).Date;
        var hora = local.ToString("HH:mm", PtBr);
        if (local.Date == hoje) return "hoje " + hora;
        if (local.Date == hoje.AddDays(-1)) return "ontem " + hora;
        return local.ToString("dd/MM/yyyy HH:mm", PtBr);
    }

    private static string Alteracoes(int n) => n == 1 ? "1 alteração não enviada" : $"{n} alterações não enviadas";

    /// <summary>Alterações que continuam na fila depois de uma sincronização aceita (o PC recusou: ex. referência ausente).</summary>
    public static string NaoAceitas(int n) =>
        n == 1 ? "1 alteração não aceita pelo computador" : $"{n} alterações não aceitas pelo computador";
}
