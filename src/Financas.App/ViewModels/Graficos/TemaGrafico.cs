using SkiaSharp;

namespace Financas.App.ViewModels.Graficos;

/// <summary>
/// Cores do tema (claro/escuro) usadas nos gráficos: textos dos eixos e da legenda, linhas de grade, dica (tooltip) e
/// o fundo do cartão (contorno que separa as fatias da rosca). Código compartilhado entre Windows e celular: cada
/// plataforma informa as suas cores por um <see cref="IFonteTemaGrafico"/>.
/// </summary>
public sealed record TemaGrafico(
    bool EhEscuro,
    SKColor Texto,
    SKColor TextoSuave,
    SKColor Grade,
    SKColor FundoCartao,
    SKColor FundoDica,
    SKColor TextoDica)
{
    /// <summary>Tema padrão para o fundo de cartão informado (cada plataforma tem o seu tom de cartão).</summary>
    public static TemaGrafico Padrao(bool escuro, SKColor fundoCartao) => escuro
        ? new TemaGrafico(true,
            Texto: new SKColor(0xE5, 0xE7, 0xEB),
            TextoSuave: new SKColor(0xA1, 0xA1, 0xAA),
            Grade: new SKColor(0xFF, 0xFF, 0xFF, 0x1F),
            FundoCartao: fundoCartao,
            FundoDica: new SKColor(0x32, 0x32, 0x36, 0xF5),
            TextoDica: new SKColor(0xF4, 0xF4, 0xF5))
        : new TemaGrafico(false,
            Texto: new SKColor(0x37, 0x41, 0x51),
            TextoSuave: new SKColor(0x6B, 0x72, 0x80),
            Grade: new SKColor(0x00, 0x00, 0x00, 0x14),
            FundoCartao: fundoCartao,
            FundoDica: new SKColor(0xFF, 0xFF, 0xFF, 0xF8),
            TextoDica: new SKColor(0x1F, 0x29, 0x37));

    public static readonly TemaGrafico Claro = Padrao(false, SKColors.White);
    public static readonly TemaGrafico Escuro = Padrao(true, new SKColor(0x2B, 0x2B, 0x2B));
}

/// <summary>O tema atual da plataforma e o aviso de quando ele muda (o usuário troca nas Configurações ou no sistema).</summary>
public interface IFonteTemaGrafico
{
    TemaGrafico Atual { get; }

    /// <summary>Disparado na thread da interface depois que o tema mudou.</summary>
    event EventHandler? Mudou;
}

/// <summary>Tema fixo (testes e quando não há interface, como na sincronização em segundo plano).</summary>
public sealed class TemaGraficoFixo(TemaGrafico tema) : IFonteTemaGrafico
{
    public TemaGrafico Atual => tema;
    public event EventHandler? Mudou { add { } remove { } }
}
