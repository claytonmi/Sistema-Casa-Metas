namespace Financas.Mobile.Infra;

/// <summary>Log do aparelho (logcat, tag "CasaMetas"). Detalhes técnicos vão para cá, nunca para a tela.</summary>
public static class Registro
{
    public const string Tag = "CasaMetas";

    public static void Erro(Exception ex, string onde)
    {
        try { Android.Util.Log.Error(Tag, $"{onde}: {ex}"); }
        catch { /* o log nunca pode derrubar o app */ }
    }

    public static void Info(string mensagem)
    {
        try { Android.Util.Log.Info(Tag, mensagem); }
        catch { /* o log nunca pode derrubar o app */ }
    }
}
