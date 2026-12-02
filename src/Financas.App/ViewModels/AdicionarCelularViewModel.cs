using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.Infra;
using Financas.Application;
using Financas.Application.Sincronizacao;
using Financas.Application.Usuarios;
using Financas.Domain.Entidades;
using Financas.Sync.Contratos;
using Financas.Sync.Servidor;
using QRCoder;

namespace Financas.App.ViewModels;

/// <summary>
/// "Adicionar celular": escolhe o usuário, abre a janela de vínculo e mostra o QR (download do APK + vínculo).
/// Fecha sozinho quando o celular vincula; <see cref="Encerrar"/> fecha a janela de vínculo ao sair.
/// </summary>
public partial class AdicionarCelularViewModel(
    UsuarioService usuarios, FamiliaService familia, VinculoService vinculo, IFonteApk apk)
    : ObservableObject
{
    private SynchronizationContext? _ui;
    private Guid? _usuarioVinculando;

    public string Titulo => "Adicionar celular";

    /// <summary>true = um celular foi vinculado; false = fechado sem vincular.</summary>
    public event EventHandler<bool>? Concluido;

    public List<Opcao<Guid>> Usuarios { get; } = [];

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(MostrarQrCommand))] private Guid? _usuarioId;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(EscolhendoUsuario))] private bool _mostrandoQr;
    [ObservableProperty] private ImageSource? _qr;
    [ObservableProperty] private string _usuarioNome = "";
    [ObservableProperty] private bool _semApk;
    [ObservableProperty] private bool _semRede;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemMensagemErro))] private string? _mensagemErro;

    public bool EscolhendoUsuario => !MostrandoQr;
    public bool TemMensagemErro => MensagemErro is not null;

    public async Task CarregarAsync()
    {
        _ui = SynchronizationContext.Current;
        Usuarios.Clear();
        foreach (var u in (await usuarios.TodosAsync(false)).OrderBy(u => u.Nome))
            Usuarios.Add(new Opcao<Guid>(u.Id, u.Nome));
        OnPropertyChanged(nameof(Usuarios));
        UsuarioId = Usuarios.FirstOrDefault()?.Valor;
        vinculo.Vinculado += AoVincular;
    }

    private bool PodeMostrarQr() => UsuarioId is not null;

    [RelayCommand(CanExecute = nameof(PodeMostrarQr))]
    private async Task MostrarQrAsync()
    {
        if (UsuarioId is not { } usuarioId) return;
        MensagemErro = null;
        try
        {
            var (familiaId, nomeFamilia) = await familia.ObterAsync();
            var ip = EnderecoLocal.Atual();
            SemRede = ip is null;
            var host = ip?.ToString() ?? Environment.MachineName;

            _usuarioVinculando = usuarioId;
            var codigo = vinculo.AbrirJanela(usuarioId);
            var url = ConviteQr.Montar(host, ServidorLocal.PortaTcp, familiaId, nomeFamilia, usuarioId, codigo);

            Qr = GerarImagem(url);
            UsuarioNome = Usuarios.FirstOrDefault(u => u.Valor == usuarioId)?.Texto ?? "";
            SemApk = apk.Caminho is null;
            MostrandoQr = true;
        }
        catch (RegraNegocioException ex)
        {
            MensagemErro = ex.Message;
        }
    }

    [RelayCommand]
    private void Fechar() => Concluido?.Invoke(this, false);

    /// <summary>Chamado quando o diálogo some (por qualquer caminho): fecha a janela de vínculo.</summary>
    public void Encerrar()
    {
        vinculo.Vinculado -= AoVincular;
        _usuarioVinculando = null;
        vinculo.FecharJanela();
    }

    /// <summary>Vem na thread do servidor HTTP: passa para a thread da interface antes de mexer no diálogo.</summary>
    private void AoVincular(Dispositivo d)
    {
        void Concluir()
        {
            if (_usuarioVinculando is { } u && d.UsuarioId == u)
            {
                _usuarioVinculando = null;
                Concluido?.Invoke(this, true);
            }
        }

        if (_ui is { } ui) ui.Post(_ => Concluir(), null);
        else Concluir();
    }

    private static BitmapImage GerarImagem(string texto)
    {
        using var gerador = new QRCodeGenerator();
        using var dados = gerador.CreateQrCode(texto, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(dados).GetGraphic(10);

        var imagem = new BitmapImage();
        imagem.BeginInit();
        imagem.CacheOption = BitmapCacheOption.OnLoad;
        imagem.StreamSource = new MemoryStream(png);
        imagem.EndInit();
        imagem.Freeze();
        return imagem;
    }
}
