using System.Globalization;
using System.Text;
using Financas.Application.Formatacao;
using Financas.Application.Lancamentos;
using Financas.Domain;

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
    /// Palavras ou expressões (sem acento, minúsculas) de cada ícone. Valem só inteiras ("conta" não pega
    /// "contabilidade", "casa" não pega "casamento"). Expressões de várias palavras ganham das palavras soltas
    /// ("renda fixa" é investimento, não salário); entre palavras soltas vale a ordem abaixo ("reserva de hotel" é
    /// viagem, porque Viagem vem antes de Investimentos).
    /// </summary>
    private static readonly (IconeCategoria Icone, string[] Palavras)[] Regras =
    [
        (IconeCategoria.Viagem, ["viagem", "viagens", "hotel", "hoteis", "hospedagem", "passagem", "passagens", "turismo", "ferias"]),
        (IconeCategoria.Investimentos, ["investimento", "investimentos", "poupanca", "reserva", "reservas", "aplicacao", "aplicacoes",
            "renda fixa", "renda variavel", "tesouro direto", "acoes", "previdencia"]),
        (IconeCategoria.Dinheiro, ["salario", "salarios", "freelance", "freelances", "freela", "freelas", "rendimento", "rendimentos",
            "renda", "rendas", "bonus", "comissao", "comissoes", "vendas", "venda", "reembolso", "reembolsos", "receita", "receitas",
            "pro-labore", "decimo", "13o"]),
        (IconeCategoria.Mercado, ["mercado", "mercados", "supermercado", "supermercados", "feira", "feiras", "hortifruti", "acougue",
            "padaria", "compras"]),
        (IconeCategoria.Alimentacao, ["alimentacao", "comida", "comidas", "restaurante", "restaurantes", "lanche", "lanches", "ifood",
            "delivery", "refeicao", "refeicoes", "almoco", "jantar"]),
        (IconeCategoria.Combustivel, ["combustivel", "combustiveis", "gasolina", "posto", "etanol", "diesel"]),
        (IconeCategoria.Transporte, ["transporte", "transportes", "carro", "carros", "uber", "onibus", "metro", "estacionamento",
            "pedagio", "pedagios", "veiculo", "veiculos", "moto", "taxi", "mobilidade"]),
        (IconeCategoria.Moradia, ["moradia", "casa", "aluguel", "alugueis", "condominio", "iptu", "lar", "reforma", "reformas",
            "manutencao"]),
        (IconeCategoria.Internet, ["internet", "telefone", "telefones", "telefonia", "celular", "celulares", "wifi"]),
        (IconeCategoria.Saude, ["saude", "drogaria", "farmacia", "remedio", "remedios", "medico", "medicos", "hospital",
            "dentista", "consulta", "consultas", "exame", "exames"]),
        (IconeCategoria.Academia, ["academia", "esporte", "esportes", "ginastica", "fitness"]),
        (IconeCategoria.Educacao, ["educacao", "escola", "faculdade", "curso", "cursos", "livro", "livros", "estudo", "estudos"]),
        (IconeCategoria.Assinaturas, ["assinatura", "assinaturas", "streaming", "netflix", "spotify", "mensalidade", "mensalidades"]),
        (IconeCategoria.Contas, ["conta", "contas", "luz", "energia", "agua", "gas", "boleto", "boletos", "imposto", "impostos",
            "taxa", "taxas", "tarifa", "tarifas"]),
        (IconeCategoria.Lazer, ["lazer", "diversao", "entretenimento", "jogos", "games", "cinema", "passeio", "passeios"]),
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
        var texto = " " + string.Join(' ', palavras) + " ";
        // 1º expressões de várias palavras (mais específicas), 2º palavras soltas; em cada passada, a ordem das regras.
        foreach (var expressoes in new[] { true, false })
            foreach (var (icone, chaves) in Regras)
                foreach (var chave in chaves)
                    if (chave.Contains(' ') == expressoes && texto.Contains(" " + chave + " ", StringComparison.Ordinal))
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

    /// <summary>Texto lido pelo leitor de tela no seletor de data: "Vencimento: Hoje".</summary>
    public static string DescricaoVencimento(string rotuloData) => "Vencimento: " + rotuloData;

    /// <summary>Tipo depois de tocar Despesa/Recebimento: só muda na criação (na edição fica o do lançamento).</summary>
    public static TipoLancamento TipoAposEscolha(bool novo, TipoLancamento atual, TipoLancamento escolhido) =>
        novo ? escolhido : atual;

    /// <summary>
    /// Categoria escolhida numa lista nova de quadradinhos: a do lançamento editado, se estiver nela; senão nenhuma
    /// (-1). Ao trocar o tipo, quem chama passa null: a escolha anterior era de outro tipo e é descartada.
    /// </summary>
    public static int IndiceCategoria(IReadOnlyList<Guid> idsNaLista, Guid? escolhida)
    {
        if (escolhida is not { } id) return -1;
        for (var i = 0; i < idsNaLista.Count; i++)
            if (idsNaLista[i] == id) return i;
        return -1;
    }

    /// <summary>Na edição, "Mais opções" abre sozinho se o lançamento já tem observação ou se repete.</summary>
    public static bool MaisOpcoesAbertasAoEditar(string? observacao, TipoRepeticao repeticao) =>
        !string.IsNullOrWhiteSpace(observacao) || repeticao != TipoRepeticao.Unico;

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
