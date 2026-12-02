using System.Globalization;
using Financas.Application.Painel;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Sincronizacao.Celular;

/// <summary>Um card do Início: valor realizado em destaque e o previsto abaixo (spec v1 §10.5).</summary>
public sealed record CardResumo(string Titulo, decimal Realizado, decimal Previsto)
{
    public string RealizadoTexto => InicioCelular.Moeda(Realizado);
    public string PrevistoTexto => $"Previsto {InicioCelular.Moeda(Previsto)}";
    public bool Negativo => Realizado < 0;
}

/// <summary>Uma linha da tela Personalizar e do painel do Início (a ordem é a posição na lista).</summary>
public sealed record ItemPainelCelular(TipoGrafico Tipo, bool Visivel, TamanhoGrafico Tamanho);

/// <summary>O que aparece no lugar dos gráficos.</summary>
public enum EstadoGraficos { Graficos, SemValores, NenhumVisivel }

/// <summary>Regras de apresentação do Início do celular (sem MAUI, testáveis).</summary>
public static class InicioCelular
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    public const string TextoSemValores = "Nenhum valor neste mês. Os gráficos aparecem quando houver lançamentos.";
    public const string TextoNenhumVisivel = "Nenhum gráfico escolhido. Toque em Personalizar para escolher.";

    /// <summary>"R$ 1.234,56" / "− R$ 10,00". Formato próprio (não "C2"): o espaço do R$ muda entre Windows e Android.</summary>
    public static string Moeda(decimal valor) =>
        (valor < 0 ? "− " : "") + "R$ " + Math.Abs(valor).ToString("N2", PtBr);

    /// <summary>Recebido, Gasto e Saldo — os mesmos totais do Windows (<see cref="ResumoService"/>).</summary>
    public static IReadOnlyList<CardResumo> Cards(ResumoMes resumo) =>
    [
        new("Recebido", resumo.Recebimentos.Realizado, resumo.Recebimentos.Previsto),
        new("Gasto", resumo.Despesas.Realizado, resumo.Despesas.Previsto),
        new("Saldo", resumo.Saldo.Realizado, resumo.Saldo.Previsto),
    ];

    /// <summary>"1 vencida" / "N vencidas"; null quando não há.</summary>
    public static string? TextoVencidas(int qtd) => qtd <= 0 ? null : qtd == 1 ? "1 vencida" : $"{qtd} vencidas";

    /// <summary>"N a vencer"; null quando não há.</summary>
    public static string? TextoAVencer(int qtd) => qtd <= 0 ? null : $"{qtd} a vencer";

    /// <summary>"2 vencidas · 3 a vencer" (só as partes que existem); null sem alertas.</summary>
    public static string? TextoAlertas(Alertas alertas)
    {
        var partes = new[] { TextoVencidas(alertas.QtdVencidas), TextoAVencer(alertas.QtdAVencer) }.OfType<string>().ToList();
        return partes.Count == 0 ? null : string.Join(" · ", partes);
    }

    /// <summary>Mês sem nenhum valor (nada pago nem pendente): mostra o estado vazio em vez dos gráficos.</summary>
    public static bool SemValores(ResumoMes resumo) =>
        resumo.Recebimentos.Realizado == 0 && resumo.Recebimentos.Previsto == 0 &&
        resumo.Despesas.Realizado == 0 && resumo.Despesas.Previsto == 0;

    public static EstadoGraficos Estado(ResumoMes resumo, int graficosVisiveis) =>
        graficosVisiveis == 0 ? EstadoGraficos.NenhumVisivel
        : SemValores(resumo) ? EstadoGraficos.SemValores
        : EstadoGraficos.Graficos;

    public static string? TextoEstado(EstadoGraficos estado) => estado switch
    {
        EstadoGraficos.SemValores => TextoSemValores,
        EstadoGraficos.NenhumVisivel => TextoNenhumVisivel,
        _ => null,
    };

    /// <summary>
    /// Painel salvo no aparelho (tabela local PainelGrafico, que não sincroniza) mesclado com o catálogo desta versão:
    /// segue a ordem salva; tipos que esta versão não conhece e repetidos são ignorados; tipos do catálogo que faltam
    /// (gráficos novos de uma versão mais nova do app) entram no fim, visíveis.
    /// </summary>
    public static IReadOnlyList<ItemPainelCelular> Mesclar(IEnumerable<PainelGrafico> salvos)
    {
        var lista = new List<ItemPainelCelular>();
        foreach (var p in salvos.OrderBy(p => p.Ordem))
        {
            if (!Enum.IsDefined(p.TipoGrafico) || lista.Any(i => i.Tipo == p.TipoGrafico)) continue;
            lista.Add(new ItemPainelCelular(p.TipoGrafico, p.Visivel, p.Tamanho));
        }
        foreach (var t in Enum.GetValues<TipoGrafico>().Where(t => lista.All(i => i.Tipo != t)))
            lista.Add(new ItemPainelCelular(t, true, TamanhoGrafico.Metade));
        return lista;
    }

    /// <summary>Linhas a gravar (a ordem é a posição; o tamanho salvo é mantido, mesmo ignorado no celular).</summary>
    public static IReadOnlyList<PainelGrafico> ParaSalvar(IEnumerable<ItemPainelCelular> itens) =>
        itens.Select((i, n) => new PainelGrafico { TipoGrafico = i.Tipo, Visivel = i.Visivel, Tamanho = i.Tamanho, Ordem = n + 1 }).ToList();

    /// <summary>Move o item de <paramref name="de"/> para <paramref name="para"/>; fora dos limites não faz nada.</summary>
    public static bool PodeMover(int de, int para, int total) => de >= 0 && de < total && para >= 0 && para < total && de != para;
}
