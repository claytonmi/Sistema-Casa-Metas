namespace Financas.Domain;

public enum TipoLancamento { Recebimento, Despesa }

public enum StatusLancamento { Pendente, Pago }

public enum TipoRecorrencia { FixoMensal, Parcelado }

public enum TipoGrafico
{
    DespesasPorCategoria = 1,
    RecebimentosPorCategoria,
    RecebidoXGasto,
    EvolucaoSaldo,
    PrevistoXRealizado,
    FixosXVariaveis,
    MaioresDespesas
}

public enum TamanhoGrafico { Metade, Inteiro }

public enum EscopoAlteracao { SoEste, EsteEProximos, Todos }

public enum IntencaoAlteracao { Normal, EdicaoEmLote, ExclusaoEmLote, Estorno, Exclusao }

public enum PapelBanco { Pc, Celular }
