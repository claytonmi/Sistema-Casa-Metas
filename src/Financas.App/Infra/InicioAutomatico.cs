using Microsoft.Win32;

namespace Financas.App.Infra;

public interface IInicioAutomatico
{
    /// <summary>true se o valor Run existe e executa este programa.</summary>
    bool EstaAtivo();

    /// <summary>Cria (com <c>--bandeja</c>) ou remove o valor Run. Lança em falha de acesso ao registro.</summary>
    void Definir(bool ativo);
}

/// <summary>
/// "Iniciar com o Windows (na bandeja)": a fonte da verdade é o próprio valor em HKCU\...\Run, criado pelo instalador.
/// </summary>
public sealed class InicioAutomatico : IInicioAutomatico
{
    private readonly string _exe = Environment.ProcessPath ?? throw new InvalidOperationException("Caminho do programa desconhecido.");

    public bool EstaAtivo()
    {
        using var chave = Registry.CurrentUser.OpenSubKey(InicioAutomaticoRegra.ChaveRun);
        return InicioAutomaticoRegra.ApontaPara(chave?.GetValue(InicioAutomaticoRegra.NomeValor) as string, _exe);
    }

    public void Definir(bool ativo)
    {
        using var chave = Registry.CurrentUser.CreateSubKey(InicioAutomaticoRegra.ChaveRun, writable: true);
        if (ativo)
            chave.SetValue(InicioAutomaticoRegra.NomeValor, InicioAutomaticoRegra.Comando(_exe), RegistryValueKind.String);
        else
            chave.DeleteValue(InicioAutomaticoRegra.NomeValor, throwOnMissingValue: false);
    }
}
