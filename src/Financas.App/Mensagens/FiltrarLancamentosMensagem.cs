namespace Financas.App.Mensagens;

public enum StatusFiltro { Todos, Pendentes, Pagos, Vencidos }

/// <summary>Pede à tela Lançamentos que aplique um filtro de situação (enviada via WeakReferenceMessenger).</summary>
public sealed record FiltrarLancamentosMensagem(StatusFiltro Filtro);
