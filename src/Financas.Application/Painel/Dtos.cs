using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Painel;

public record Totais(decimal Realizado, decimal Previsto);

public record ResumoMes(Totais Recebimentos, Totais Despesas, Totais Saldo, IReadOnlyList<Lancamento> Ultimos);

public record Alertas(int QtdVencidas, decimal TotalVencidas, int QtdAVencer, decimal TotalAVencer);

/// <param name="Tipo">Só em "Recebimentos x Despesas": de que lado a fatia entra no saldo (o rótulo é só texto).</param>
public record Fatia(string Rotulo, decimal Valor, string Cor, TipoLancamento? Tipo = null);

public record SerieMensal(DateOnly Mes, decimal Recebido, decimal Gasto);

public record PontoSaldo(int Dia, decimal Realizado, decimal Previsto);
