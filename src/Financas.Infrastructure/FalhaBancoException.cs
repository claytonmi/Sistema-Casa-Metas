namespace Financas.Infrastructure;

public class FalhaBancoException(string caminho, Exception inner)
    : Exception($"Falha ao abrir ou atualizar o banco de dados em '{caminho}'.", inner)
{
    public string Caminho { get; } = caminho;
}
