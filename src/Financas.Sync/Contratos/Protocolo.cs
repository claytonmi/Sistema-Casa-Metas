namespace Financas.Sync.Contratos;

public static class Protocolo
{
    public const int Versao = 1;
    public const int PortaTcp = 47800;
    public const int PortaUdp = 47801;

    /// <summary>Cabeçalho HTTP em claro com a versão do celular, conferido pelo PC antes de decifrar qualquer coisa.</summary>
    public const string CabecalhoVersao = "X-Protocolo";

    public const string MensagemAtualizeApp = "Atualize o app no celular.";
    public const string MensagemAtualizeWindows = "Atualize o sistema no Windows.";

    /// <summary>Erro "protocolo" com a mensagem conforme quem está atrás: o celular ou o PC.</summary>
    public static ErroSync ErroVersao(int versaoCelular, int versaoPc) =>
        new("protocolo", versaoCelular < versaoPc ? MensagemAtualizeApp : MensagemAtualizeWindows);
}
