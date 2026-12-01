using Financas.Domain.Entidades;

namespace Financas.Application.Painel;

public record Totais(decimal Realizado, decimal Previsto);

public record ResumoMes(Totais Recebimentos, Totais Despesas, Totais Saldo, IReadOnlyList<Lancamento> Ultimos);

public record Alertas(int QtdVencidas, decimal TotalVencidas, int QtdAVencer, decimal TotalAVencer);

public record Fatia(string Rotulo, decimal Valor, string Cor);

public record SerieMensal(DateOnly Mes, decimal Recebido, decimal Gasto);

public record PontoSaldo(int Dia, decimal Realizado, decimal Previsto);
