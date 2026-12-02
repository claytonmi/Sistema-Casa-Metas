using Financas.App.ViewModels;
using Financas.Domain;

namespace Financas.App.Infra;

public interface IDialogos
{
    Task<bool> ConfirmarAsync(string titulo, string msg);
    Task MostrarErroAsync(string msg);
    /// <summary>Pergunta o escopo de uma alteração recorrente; null se cancelado.</summary>
    Task<EscopoAlteracao?> PerguntarEscopoAsync();
    /// <summary>Abre o formulário de lançamento num diálogo; true se foi salvo.</summary>
    Task<bool> MostrarFormularioAsync(LancamentoFormularioViewModel formulario);
    /// <summary>Abre o diálogo de baixa (data e valor); true se a baixa foi gravada.</summary>
    Task<bool> MostrarBaixaAsync(DarBaixaViewModel baixa);
    /// <summary>Pede uma data; null se cancelado.</summary>
    Task<DateOnly?> PerguntarDataAsync(string titulo, string msg, DateOnly padrao);
    /// <summary>Abre o diálogo de personalização do painel; true se houve alteração gravada.</summary>
    Task<bool> MostrarPersonalizarPainelAsync(PersonalizarPainelViewModel painel);
    /// <summary>Abre o formulário de categoria; true se foi salvo.</summary>
    Task<bool> MostrarCategoriaAsync(CategoriaFormularioViewModel formulario);
    /// <summary>Abre o formulário de usuário; true se foi salvo.</summary>
    Task<bool> MostrarUsuarioAsync(UsuarioFormularioViewModel formulario);
    /// <summary>Abre o diálogo de configuração da família (primeira execução); true se configurada, false se o usuário saiu.</summary>
    Task<bool> MostrarConfigurarFamiliaAsync(ConfigurarFamiliaViewModel formulario);
    /// <summary>Abre "Adicionar celular"; true se um celular foi vinculado. Fecha a janela de vínculo ao sair.</summary>
    Task<bool> MostrarAdicionarCelularAsync(AdicionarCelularViewModel adicionar);
    /// <summary>Pergunta onde salvar um arquivo; null se cancelado.</summary>
    string? EscolherArquivoParaSalvar(string titulo, string nomeSugerido, string filtro);
}
