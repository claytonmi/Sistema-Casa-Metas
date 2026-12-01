using Financas.Application.Configuracoes;

namespace Financas.App.Infra;

/// <summary>Aplica o tema visual da aplicação (usado na inicialização e nas configurações).</summary>
public interface ITemaAplicador
{
    void Aplicar(TemaApp tema);
}
