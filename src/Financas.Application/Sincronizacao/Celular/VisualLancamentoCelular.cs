using System.Globalization;
using System.Text;
using Financas.Application.Formatacao;
using Financas.Application.Lancamentos;

namespace Financas.Application.Sincronizacao.Celular;

/// <summary>Ícone do quadradinho da categoria no formulário do celular (o app escolhe o desenho de cada um).</summary>
public enum IconeCategoria
{
    /// <summary>Nome desconhecido: o celular mostra uma bolinha com a cor da categoria.</summary>
    Nenhum,
    Mercado, Alimentacao, Combustivel, Transporte, Moradia, Contas, Internet, Saude, Academia, Educacao, Assinaturas,
    Lazer, Viagem, Vestuario, Pets, Filhos, Presentes, Investimentos, Dinheiro, Outros,
}

/// <summary>Textos e ícones do visual do formulário de lançamento do celular (sem MAUI, testáveis).</summary>
public static class VisualLancamentoCelular
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    /// <summary>
    /// Palavras (sem acento, minúsculas) de cada ícone, na ordem de prioridade. Palavras curtas (até 4 letras) só
    /// valem inteiras ("casa" não pega "casamento"); as demais valem também como começo ("carro" pega "carros").
    /// </summary>
    private static readonly (IconeCategoria Icone, string[] Palavras)[] Regras =
    [
        (IconeCategoria.Investimentos, ["investimento", "investimentos", "poupanca", "reserva", "aplicacao", "aplicacoes"]),
        (IconeCategoria.Dinheiro, ["salario", "salarios", "freelance", "freela", "rendimento", "rendimentos", "renda", "bonus",
            "comissao", "comissoes", "vendas", "venda", "reembolso", "receita", "receitas", "pro-labore", "decimo"]),
        (IconeCategoria.Mercado, ["mercado", "supermercado", "feira", "hortifruti", "acougue", "padaria", "compras"]),
        (IconeCategoria.Alimentacao, ["alimentacao", "comida", "restaurante", "restaurantes", "lanche", "lanches", "ifood",
            "delivery", "refeicao", "refeicoes", "almoco", "jantar"]),
        (IconeCategoria.Combustivel, ["combustivel", "gasolina", "posto", "etanol", "diesel"]),
        (IconeCategoria.Transporte, ["transporte", "carro", "uber", "onibus", "metro", "estacionamento", "pedagio", "veiculo",
            "moto", "taxi", "mobilidade"]),
        (IconeCategoria.Moradia, ["moradia", "casa", "aluguel", "condominio", "iptu", "lar", "reforma", "manutencao"]),
        (IconeCategoria.Internet, ["internet", "telefone", "telefonia", "celular", "wifi"]),
        (IconeCategoria.Saude, ["saude", "drogaria", "farmacia", "remedio", "remedios", "medico", "medicos", "hospital",
            "dentista", "consulta", "consultas", "exame", "exames"]),
        (IconeCategoria.Academia, ["academia", "esporte", "esportes", "ginastica", "fitness"]),
        (IconeCategoria.Educacao, ["educacao", "escola", "faculdade", "curso", "cursos", "livro", "livros", "estudo", "estudos"]),
        (IconeCategoria.Assinaturas, ["assinatura", "assinaturas", "streaming", "netflix", "spotify", "mensalidade", "mensalidades"]),
        (IconeCategoria.Contas, ["conta", "contas", "luz", "energia", "agua", "gas", "boleto", "boletos", "imposto", "impostos",
            "taxa", "taxas", "tarifa", "tarifas"]),
        (IconeCategoria.Lazer, ["lazer", "diversao", "entretenimento", "jogos", "games", "cinema", "passeio", "passeios"]),
        (IconeCategoria.Viagem, ["viagem", "viagens", "hotel", "passagem", "passagens", "turismo", "ferias"]),
        (IconeCategoria.Vestuario, ["vestuario", "roupa", "roupas", "calcado", "calcados", "moda"]),
        (IconeCategoria.Pets, ["pet", "pets", "veterinario", "racao", "animal", "animais"]),
        (IconeCategoria.Filhos, ["filho", "filhos", "filha", "filhas", "crianca", "criancas", "bebe"]),
        (IconeCategoria.Presentes, ["presente", "presentes", "doacao", "doacoes", "dizimo"]),
        (IconeCategoria.Outros, ["outro", "outros", "outra", "outras", "diversos", "geral", "variados"]),
    ];

    /// <summary>Ícone pelo nome da categoria (as categorias são do usuário e não guardam ícone).</summary>
    public static IconeCategoria IconeDe(string? nomeCategoria)
    {
        var palavras = Palavras(nomeCategoria);
        if (palavras.Count == 0) return IconeCategoria.Nenhum;
        foreach (var (icone, chaves) in Regras)
            foreach (var palavra in palavras)
                foreach (var chave in chaves)
                    if (palavra == chave || (chave.Length > 4 && palavra.StartsWith(chave, StringComparison.Ordinal)))
                        return icone;
        return IconeCategoria.Nenhum;
    }

    /// <summary>"Hoje", "Ontem" ou a data em dd/MM/yyyy.</summary>
    public static string RotuloData(DateOnly data, DateOnly hoje) =>
        data == hoje ? "Hoje"
        : data == hoje.AddDays(-1) ? "Ontem"
        : data.ToString("dd/MM/yyyy", PtBr);

    /// <summary>Valor grande do topo: "R$ 1.234,56" enquanto se digita; vazio ou inválido mostra "R$ 0,00".</summary>
    public static string ValorEmDestaque(string? texto) =>
        InicioCelular.Moeda(ValorParser.TryParse(texto, out var valor) ? valor : 0m);

    /// <summary>Tamanho da letra do valor grande: diminui para valores longos caberem numa linha.</summary>
    public static double TamanhoValorEmDestaque(string textoValor) => textoValor.Length switch
    {
        <= 11 => 46,
        <= 14 => 38,
        _ => 30,
    };

    /// <summary>Legenda acima do valor grande (no parcelado diz se é o total ou a parcela, como o rótulo antigo).</summary>
    public static string LegendaValor(TipoRepeticao repeticao, bool novo) =>
        repeticao == TipoRepeticao.Parcelado ? (novo ? "Valor total" : "Valor da parcela") : "Valor do lançamento";

    public static string TextoSalvar(bool novo, bool salvando) =>
        salvando ? "Salvando…" : novo ? "Salvar lançamento" : "Salvar alterações";

    private static List<string> Palavras(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return [];
        var sb = new StringBuilder();
        foreach (var ch in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(ch) || ch == '-' ? char.ToLowerInvariant(ch) : ' ');
        }
        return sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
    }
}
