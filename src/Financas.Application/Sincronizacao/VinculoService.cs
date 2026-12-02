using System.Security.Cryptography;
using System.Text;
using Financas.Application.Abstracoes;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Sync.Contratos;

namespace Financas.Application.Sincronizacao;

/// <summary>
/// Vínculo de celulares (spec §8.4). A janela fica aberta só enquanto a tela "Adicionar celular" estiver aberta;
/// o código vale uma única vez e abrir a janela de novo troca o código. Singleton: o estado fica em memória.
/// </summary>
public class VinculoService(IUnitOfWorkFactory fabrica, IRelogio relogio)
{
    public const int TamanhoMaximoNome = 100;

    private readonly SemaphoreSlim _trava = new(1, 1);
    private readonly object _estado = new();
    private string? _codigo;
    private Guid _usuarioId;

    /// <summary>
    /// Disparado depois de gravar o novo dispositivo, na thread de quem chamou <see cref="ConcluirAsync"/> — em uso
    /// real, a do servidor HTTP, não a da interface. Assinantes de UI devem passar para o Dispatcher.
    /// </summary>
    public event Action<Dispositivo>? Vinculado;

    public bool JanelaAberta
    {
        get { lock (_estado) return _codigo is not null; }
    }

    /// <summary>Código da janela aberta (null se fechada): o servidor deriva dele a chave do pedido de vínculo.</summary>
    public string? CodigoAtual
    {
        get { lock (_estado) return _codigo; }
    }

    /// <summary>Abre (ou reabre) a janela para o usuário e devolve o novo código; o anterior deixa de valer.</summary>
    public string AbrirJanela(Guid usuarioId)
    {
        var codigo = Chaves.NovoCodigoVinculo();
        lock (_estado)
        {
            _codigo = codigo;
            _usuarioId = usuarioId;
        }
        return codigo;
    }

    public void FecharJanela()
    {
        lock (_estado) _codigo = null;
    }

    public async Task<RespostaVinculo> ConcluirAsync(string codigo, PedidoVinculo p)
    {
        Dispositivo dispositivo;
        RespostaVinculo resposta;

        // Uma conclusão por vez: a segunda tentativa com o mesmo código já o encontra consumido.
        await _trava.WaitAsync();
        try
        {
            string? esperado;
            Guid usuarioJanela;
            lock (_estado) (esperado, usuarioJanela) = (_codigo, _usuarioId);
            if (esperado is null || !CodigoIgual(esperado, codigo))
                throw Erro("invalido", "Código de vínculo inválido ou expirado. Abra \"Adicionar celular\" no computador e leia o QR de novo.");

            await using var uow = await fabrica.CriarAsync();
            var familiaId = Guid.TryParse(await uow.Configuracoes.ObterAsync(FamiliaService.ChaveId), out var f) ? f : Guid.Empty;
            var chave = await uow.Configuracoes.ObterAsync(FamiliaService.ChaveChave);
            if (familiaId == Guid.Empty || chave is null || p.FamiliaId != familiaId)
                throw Erro("familia", "Este computador pertence a outra família.");

            var usuario = await uow.Usuarios.ObterAsync(p.UsuarioId);
            if (p.UsuarioId != usuarioJanela || usuario is null || !usuario.Ativo)
                throw Erro("invalido", "Usuário inválido para este vínculo.");

            dispositivo = new Dispositivo
            {
                Id = Guid.NewGuid(),
                UsuarioId = usuario.Id,
                Nome = NormalizarNome(p.NomeAparelho),
                VinculadoEm = relogio.AgoraUtc,
                Revogado = false
            };
            uow.Dispositivos.Adicionar(dispositivo);
            await uow.SalvarAsync();

            // Uso único: consome o código só se ele ainda for o da janela (não foi reaberta no meio).
            lock (_estado)
                if (ReferenceEquals(_codigo, esperado)) _codigo = null;

            resposta = new RespostaVinculo(
                dispositivo.Id,
                Chaves.DerivarDispositivo(Convert.FromBase64String(chave), dispositivo.Id),
                await uow.Configuracoes.ObterAsync(FamiliaService.ChaveNome) ?? "",
                usuario.Nome);
        }
        finally
        {
            _trava.Release();
        }

        Vinculado?.Invoke(dispositivo);
        return resposta;
    }

    private static bool CodigoIgual(string esperado, string recebido) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(esperado), Encoding.UTF8.GetBytes(recebido ?? ""));

    private static string NormalizarNome(string? nome)
    {
        var n = (nome ?? "").Trim();
        if (n.Length == 0) return "Celular";
        return n.Length > TamanhoMaximoNome ? n[..TamanhoMaximoNome].TrimEnd() : n;
    }

    private static ErroSyncException Erro(string codigo, string mensagem) => new(new ErroSync(codigo, mensagem));
}
