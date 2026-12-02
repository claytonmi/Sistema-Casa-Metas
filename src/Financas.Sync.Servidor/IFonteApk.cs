namespace Financas.Sync.Servidor;

/// <summary>APK do app Android que o PC entrega (null quando a instalação não o incluiu).</summary>
public interface IFonteApk
{
    string? Caminho { get; }
    int? VersionCode { get; }
}
