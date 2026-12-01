using Financas.Domain;

namespace Financas.App.Infra;

public interface IDialogos
{
    Task<bool> ConfirmarAsync(string titulo, string msg);
    Task MostrarErroAsync(string msg);
    /// <summary>Pergunta o escopo de uma alteração recorrente; null se cancelado.</summary>
    Task<EscopoAlteracao?> PerguntarEscopoAsync();
}
