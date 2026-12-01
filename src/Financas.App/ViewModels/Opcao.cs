namespace Financas.App.ViewModels;

/// <summary>Par valor/texto para ComboBox (SelectedValuePath="Valor", DisplayMemberPath="Texto").</summary>
public sealed record Opcao<T>(T Valor, string Texto);
