using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Sync.Contratos;

namespace Financas.Application.Sincronizacao;

/// <summary>
/// Decide se um registro recebido de outro aparelho substitui o local (spec §8.2/§8.3). Vale igual no PC e no celular.
/// Lançamento: "gerado não vence existente" e "pagamento nunca se perde"; demais tipos: só "último a alterar vence".
/// </summary>
public static class DecisaoMesclagem
{
    public static bool Aplicar(RegistroDto recebido, EntidadeSincronizavel? local)
    {
        if (local is null) return true;
        var maisRecente = MaisRecente(recebido, local);
        if (local is not Lancamento loc) return maisRecente;

        if (recebido.Gerado) return false;

        // Uma ocorrência gerada e nunca editada não é alteração de ninguém: perde para uma edição real mesmo com um
        // carimbo posterior (ex.: relógio do aparelho que a gerou adiantado). As regras do pagamento continuam valendo.
        if (loc.Gerado) maisRecente = true;

        var recPago = ConversorRegistros.StatusDe(recebido) == StatusLancamento.Pago && !recebido.Excluido;
        var locPago = loc.Status == StatusLancamento.Pago && !loc.Excluido;

        if (locPago && !recPago)
            return AcaoExplicita(recebido.Intencao) && recebido.Versao >= loc.VersaoPagamento && maisRecente;
        if (recPago && !locPago)
            return AcaoExplicita(loc.Intencao) && loc.Versao > recebido.Versao ? maisRecente : true;
        return maisRecente;
    }

    /// <summary>(AlteradoEm, AlteradoPorDispositivo) do recebido é estritamente maior que o do local.</summary>
    public static bool MaisRecente(RegistroDto recebido, EntidadeSincronizavel local)
    {
        var c = ConversorRegistros.ParaUtc(recebido.AlteradoEm).Ticks.CompareTo(ConversorRegistros.ParaUtc(local.AlteradoEm).Ticks);
        if (c != 0) return c > 0;
        return Nullable.Compare(recebido.AlteradoPorDispositivo, local.AlteradoPorDispositivo) > 0;
    }

    private static bool AcaoExplicita(IntencaoAlteracao i) => i is IntencaoAlteracao.Estorno or IntencaoAlteracao.Exclusao;
}
