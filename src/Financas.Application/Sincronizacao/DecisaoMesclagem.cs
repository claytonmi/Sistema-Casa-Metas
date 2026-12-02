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
        var c = Utc(recebido.AlteradoEm).Ticks.CompareTo(Utc(local.AlteradoEm).Ticks);
        if (c != 0) return c > 0;
        return Nullable.Compare(recebido.AlteradoPorDispositivo, local.AlteradoPorDispositivo) > 0;
    }

    /// <summary>Carimbos são UTC; valores lidos do SQLite vêm como Unspecified e já estão em UTC.</summary>
    private static DateTime Utc(DateTime d) => d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : d;

    private static bool AcaoExplicita(IntencaoAlteracao i) => i is IntencaoAlteracao.Estorno or IntencaoAlteracao.Exclusao;
}
