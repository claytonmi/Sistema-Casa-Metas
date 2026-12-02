using Financas.App.Infra;

namespace Financas.App.Tests;

public class InicioAutomaticoRegraTests
{
    private const string Exe = @"C:\Program Files\Sistema Casa & Metas\Financas.App.exe";

    [Fact]
    public void Comando_poe_o_exe_entre_aspas_e_o_argumento_bandeja()
    {
        Assert.Equal("\"" + Exe + "\" --bandeja", InicioAutomaticoRegra.Comando(Exe));
    }

    [Fact]
    public void Comando_gerado_aponta_para_o_mesmo_exe()
    {
        Assert.True(InicioAutomaticoRegra.ApontaPara(InicioAutomaticoRegra.Comando(Exe), Exe));
    }

    [Theory]
    [InlineData(@"""C:\PROGRAM FILES\Sistema Casa & Metas\FINANCAS.APP.EXE"" --bandeja")]
    [InlineData(@"  ""C:\Program Files\Sistema Casa & Metas\Financas.App.exe""")]
    public void Aponta_para_ignorando_caixa_espacos_e_argumentos(string comando)
    {
        Assert.True(InicioAutomaticoRegra.ApontaPara(comando, Exe));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"""D:\Outro\Financas.App.exe"" --bandeja")]
    [InlineData("\"sem fim")]
    public void Nao_aponta_para_quando_vazio_outro_exe_ou_invalido(string? comando)
    {
        Assert.False(InicioAutomaticoRegra.ApontaPara(comando, Exe));
    }

    [Fact]
    public void Extrai_programa_sem_aspas_ate_o_primeiro_espaco()
    {
        Assert.Equal(@"C:\App\x.exe", InicioAutomaticoRegra.ExtrairPrograma(@"C:\App\x.exe --bandeja"));
    }

    [Theory]
    [InlineData(new[] { "--bandeja" }, true)]
    [InlineData(new[] { "--BANDEJA" }, true)]
    [InlineData(new[] { "outro", "--bandeja" }, true)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "--bandejas" }, false)]
    public void Reconhece_o_argumento_bandeja(string[] argumentos, bool esperado)
    {
        Assert.Equal(esperado, InicioAutomaticoRegra.IniciarNaBandeja(argumentos));
    }
}
