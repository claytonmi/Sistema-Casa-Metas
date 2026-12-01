namespace Financas.Application;

/// <summary>Violação de regra de negócio; a mensagem é em português e vai direto para a UI.</summary>
public class RegraNegocioException(string mensagem) : Exception(mensagem);
