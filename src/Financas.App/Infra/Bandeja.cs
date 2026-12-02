using System.IO;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace Financas.App.Infra;

/// <summary>
/// Ícone perto do relógio, com o menu Abrir/Sair. Duplo clique abre. Usa o NotifyIcon do WinForms
/// (o WPF-UI 4.3.0 não traz um), que funciona no laço de mensagens do Dispatcher do WPF.
/// </summary>
public sealed class Bandeja : IDisposable
{
    public const string TextoPrimeiraVez = "O Sistema Casa & Metas continua na bandeja para sincronizar com os celulares.";
    private const string Titulo = "Sistema Casa & Metas";

    private readonly Forms.NotifyIcon _icone;
    private readonly Drawing.Icon _imagem;
    private readonly string _arquivoAvisoMostrado;

    public Bandeja(CaminhoBanco caminho, Action abrir, Action sair)
    {
        var info = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/financas.ico"))
            ?? throw new InvalidOperationException("Ícone do aplicativo não encontrado.");
        using (var fluxo = info.Stream) _imagem = new Drawing.Icon(fluxo, Forms.SystemInformation.SmallIconSize);

        var menu = new Forms.ContextMenuStrip();
        var itemAbrir = new Forms.ToolStripMenuItem("Abrir", null, (_, _) => abrir());
        itemAbrir.Font = new Drawing.Font(itemAbrir.Font, Drawing.FontStyle.Bold);
        menu.Items.Add(itemAbrir);
        menu.Items.Add(new Forms.ToolStripMenuItem("Sair", null, (_, _) => sair()));

        _icone = new Forms.NotifyIcon
        {
            Icon = _imagem,
            Text = Titulo,
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icone.MouseDoubleClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) abrir(); };

        // Marca de "aviso já mostrado" ao lado do banco: é deste PC, não vai para a sincronização.
        var pasta = Path.GetDirectoryName(Path.GetFullPath(caminho.Valor)) ?? ".";
        _arquivoAvisoMostrado = Path.Combine(pasta, "bandeja-aviso-mostrado.txt");
    }

    /// <summary>Balão "continua na bandeja", só na primeira vez que a janela é escondida.</summary>
    public void AvisarPrimeiraVez()
    {
        try
        {
            if (File.Exists(_arquivoAvisoMostrado)) return;
            _icone.ShowBalloonTip(5000, Titulo, TextoPrimeiraVez, Forms.ToolTipIcon.Info);
            File.WriteAllText(_arquivoAvisoMostrado, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        }
        catch (Exception ex)
        {
            RegistroErros.Gravar(ex); // aviso é cortesia: falhar aqui não pode impedir de esconder a janela
        }
    }

    public void Dispose()
    {
        _icone.Visible = false;
        _icone.ContextMenuStrip?.Dispose();
        _icone.Dispose();
        _imagem.Dispose();
    }
}
