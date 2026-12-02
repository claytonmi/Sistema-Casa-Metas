using Android.Content.Res;
using Microsoft.Maui.Handlers;

namespace Financas.Mobile.Views;

/// <summary>Campos que ficam dentro das pílulas do formulário: sem a linha de baixo do Android (a pílula já é a borda).</summary>
public sealed class EntradaSemLinha : Entry;

/// <inheritdoc cref="EntradaSemLinha"/>
public sealed class EditorSemLinha : Editor;

/// <inheritdoc cref="EntradaSemLinha"/>
public sealed class SeletorSemLinha : Picker;

/// <inheritdoc cref="EntradaSemLinha"/>
public sealed class DataSemLinha : DatePicker;

public static class ControlesFolha
{
    /// <summary>Some com a linha (o "tint" do fundo nativo) só nos controles acima; os outros campos do app não mudam.</summary>
    public static void Registrar()
    {
        var transparente = ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
        EntryHandler.Mapper.AppendToMapping("SemLinha", (h, v) => { if (v is EntradaSemLinha) h.PlatformView.BackgroundTintList = transparente; });
        EditorHandler.Mapper.AppendToMapping("SemLinha", (h, v) => { if (v is EditorSemLinha) h.PlatformView.BackgroundTintList = transparente; });
        PickerHandler.Mapper.AppendToMapping("SemLinha", (h, v) => { if (v is SeletorSemLinha) h.PlatformView.BackgroundTintList = transparente; });
        DatePickerHandler.Mapper.AppendToMapping("SemLinha", (h, v) => { if (v is DataSemLinha) h.PlatformView.BackgroundTintList = transparente; });
    }
}
