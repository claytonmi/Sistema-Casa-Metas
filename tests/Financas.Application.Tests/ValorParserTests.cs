using Financas.Application.Formatacao;

namespace Financas.Application.Tests;

public class ValorParserTests
{
    [Theory]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("1234,5", 1234.5)]
    [InlineData("R$ 50", 50)]
    [InlineData(" 0,01 ", 0.01)]
    public void ValorParser_Aceita(string t, decimal esperado)
    {
        Assert.True(ValorParser.TryParse(t, out var v));
        Assert.Equal(esperado, v);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("")]
    [InlineData(null)]
    public void ValorParser_Rejeita(string? t) => Assert.False(ValorParser.TryParse(t, out _));
}
