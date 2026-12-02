using System.Diagnostics;
using System.IO;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.Infra;
using Financas.Application.Configuracoes;

namespace Financas.App.ViewModels;

public partial class ConfiguracoesViewModel : ObservableObject
{
    private readonly ConfiguracaoService _configuracao;
    private readonly ITemaAplicador _temaAplicador;
    private readonly IDialogos _dialogos;
    private readonly IInicioAutomatico _inicioAutomatico;
    private bool _carregando;

    public ConfiguracoesViewModel(
        ConfiguracaoService configuracao, ITemaAplicador temaAplicador, IDialogos dialogos, CaminhoBanco caminho,
        FamiliaViewModel familia, IInicioAutomatico inicioAutomatico)
    {
        Familia = familia;
        _configuracao = configuracao;
        _temaAplicador = temaAplicador;
        _dialogos = dialogos;
        _inicioAutomatico = inicioAutomatico;
        CaminhoBanco = caminho.Valor;
        Versao = LerVersao();
    }

    public IReadOnlyList<Opcao<TemaApp>> Temas { get; } =
    [
        new(TemaApp.Sistema, "Sistema"),
        new(TemaApp.Claro, "Claro"),
        new(TemaApp.Escuro, "Escuro"),
    ];

    public FamiliaViewModel Familia { get; }
    public string CaminhoBanco { get; }
    public string Versao { get; }

    [ObservableProperty] private TemaApp _tema = TemaApp.Sistema;

    /// <summary>"Iniciar com o Windows (na bandeja)": espelha o valor Run do registro (criado pelo instalador).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarAvisoInicioDesligado))]
    private bool _iniciarComWindows = true;

    public bool MostrarAvisoInicioDesligado => !IniciarComWindows;

    public async Task CarregarAsync()
    {
        _carregando = true;
        try
        {
            Tema = await _configuracao.ObterTemaAsync();
            IniciarComWindows = LerInicioAutomatico();
        }
        finally { _carregando = false; }
        await Familia.CarregarAsync();
    }

    private bool LerInicioAutomatico()
    {
        try { return _inicioAutomatico.EstaAtivo(); }
        catch (Exception ex)
        {
            RegistroErros.Gravar(ex);
            return false;
        }
    }

    partial void OnIniciarComWindowsChanged(bool value)
    {
        if (_carregando) return;
        try
        {
            _inicioAutomatico.Definir(value);
        }
        catch (Exception ex)
        {
            RegistroErros.Gravar(ex);
            _ = _dialogos.MostrarErroAsync($"Não foi possível alterar o início com o Windows: {ex.Message}");
            _carregando = true;
            try { IniciarComWindows = LerInicioAutomatico(); }
            finally { _carregando = false; }
        }
    }

    /// <summary>Aplica na hora e persiste em seguida.</summary>
    partial void OnTemaChanged(TemaApp value)
    {
        if (_carregando) return;
        _temaAplicador.Aplicar(value);
        _ = PersistirTemaAsync(value);
    }

    private async Task PersistirTemaAsync(TemaApp tema)
    {
        try { await _configuracao.DefinirTemaAsync(tema); }
        catch (Exception ex) { await _dialogos.MostrarErroAsync($"Não foi possível salvar o tema: {ex.Message}"); }
    }

    [RelayCommand]
    private void AbrirPasta()
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{CaminhoBanco}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _ = _dialogos.MostrarErroAsync($"Não foi possível abrir a pasta: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task FazerBackupAsync()
    {
        var destino = _dialogos.EscolherArquivoParaSalvar(
            "Fazer backup", $"financas-backup-{DateTime.Today:yyyyMMdd}.db", "Banco SQLite (*.db)|*.db");
        if (destino is null) return;
        if (string.Equals(Path.GetFullPath(destino), Path.GetFullPath(CaminhoBanco), StringComparison.OrdinalIgnoreCase))
        {
            await _dialogos.MostrarErroAsync("Escolha outro arquivo: este é o banco em uso.");
            return;
        }
        try
        {
            await Task.Run(() => File.Copy(CaminhoBanco, destino, overwrite: true));
        }
        catch (Exception ex)
        {
            await _dialogos.MostrarErroAsync($"Não foi possível fazer o backup: {ex.Message}");
        }
    }

    private static string LerVersao()
    {
        var info = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(info)) return "1.0.0";
        var i = info.IndexOf('+');
        return i > 0 ? info[..i] : info;
    }
}
