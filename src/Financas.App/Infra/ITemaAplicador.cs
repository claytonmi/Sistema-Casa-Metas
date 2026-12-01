using Financas.Application.Configuracoes;

namespace Financas.App.Infra;

/// <summary>Aplica o tema visual da aplicação (usado na inicialização e nas configurações).</summary>
public interface ITemaAplicador
{
    /// <summary>Aplica o tema; "Sistema" passa a acompanhar o Windows, os demais desligam o acompanhamento.</summary>
    void Aplicar(TemaApp tema);
    /// <summary>Informa a janela principal, necessária para acompanhar o tema do sistema.</summary>
    void Definir(System.Windows.Window janela);
}
