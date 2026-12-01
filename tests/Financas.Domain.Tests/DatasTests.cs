using Financas.Domain.Regras;

namespace Financas.Domain.Tests;

public class DatasTests
{
    [Theory]
    [InlineData(2026, 2, 31, 2026, 2, 28)]
    [InlineData(2028, 2, 31, 2028, 2, 29)]
    [InlineData(2026, 4, 31, 2026, 4, 30)]
    [InlineData(2026, 1, 15, 2026, 1, 15)]
    public void NoDia_LimitaAoUltimoDiaDoMes(int a, int m, int d, int ea, int em, int ed)
        => Assert.Equal(new DateOnly(ea, em, ed), Datas.NoDia(a, m, d));

    [Fact]
    public void PrimeiroDia_RetornaDiaUmDoMes()
        => Assert.Equal(new DateOnly(2026, 5, 1), Datas.PrimeiroDia(new DateOnly(2026, 5, 17)));

    [Theory]
    [InlineData(2026, 2, 10, 2026, 2, 28)]
    [InlineData(2028, 2, 1, 2028, 2, 29)]
    [InlineData(2026, 12, 31, 2026, 12, 31)]
    public void UltimoDia_RetornaUltimoDiaDoMes(int a, int m, int d, int ea, int em, int ed)
        => Assert.Equal(new DateOnly(ea, em, ed), Datas.UltimoDia(new DateOnly(a, m, d)));
}
