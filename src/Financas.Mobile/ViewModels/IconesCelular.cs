using Financas.Application.Sincronizacao.Celular;

namespace Financas.Mobile.ViewModels;

/// <summary>
/// Desenhos da fonte Material Icons (Resources/Fonts/MaterialIcons-Regular.otf, Apache 2.0, licença em
/// Resources/Licencas). Cada texto é um caractere da fonte; use com FontFamily="MaterialIcons".
/// </summary>
public static class IconesCelular
{
    public const string Fonte = "MaterialIcons";

    public const string Fechar = "";        // close
    public const string SetaBaixo = "";     // arrow_downward
    public const string SetaCima = "";      // arrow_upward
    public const string Calendario = "";    // calendar_today
    public const string Ajustes = "";       // tune
    public const string Expandir = "";      // expand_more
    public const string Recolher = "";      // expand_less
    public const string Marcado = "";       // check
    public const string Inicio = "\uE88A";   // home
    public const string Lancamentos = "\uE8B0"; // receipt
    public const string Anterior = "\uE5CB"; // chevron_left
    public const string Proximo = "\uE5CC";  // chevron_right
    public const string Sincronizar = "\uE627"; // sync

    /// <summary>null = sem desenho (a tela mostra a bolinha com a cor da categoria).</summary>
    public static string? DaCategoria(IconeCategoria icone) => icone switch
    {
        IconeCategoria.Mercado => "",       // shopping_cart
        IconeCategoria.Alimentacao => "",   // restaurant
        IconeCategoria.Combustivel => "",   // local_gas_station
        IconeCategoria.Transporte => "",    // directions_car
        IconeCategoria.Moradia => "",       // home
        IconeCategoria.Contas => "",        // bolt
        IconeCategoria.Internet => "",      // wifi
        IconeCategoria.Saude => "",         // local_pharmacy
        IconeCategoria.Academia => "",      // fitness_center
        IconeCategoria.Educacao => "",      // school
        IconeCategoria.Assinaturas => "",   // autorenew
        IconeCategoria.Lazer => "",         // sports_esports
        IconeCategoria.Viagem => "",        // flight
        IconeCategoria.Vestuario => "",     // checkroom
        IconeCategoria.Pets => "",          // pets
        IconeCategoria.Filhos => "",        // child_care
        IconeCategoria.Presentes => "",     // card_giftcard
        IconeCategoria.Investimentos => "", // savings
        IconeCategoria.Dinheiro => "",      // payments
        IconeCategoria.Outros => "",        // more_horiz
        _ => null,
    };
}
