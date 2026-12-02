using System.Text.Json;
using System.Text.Json.Serialization;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Sync.Contratos;

namespace Financas.Application.Sincronizacao;

/// <summary>
/// Converte entidades sincronizáveis em <see cref="RegistroDto"/> e de volta. Os carimbos de sincronização viajam
/// no próprio DTO; <see cref="RegistroDto.Dados"/> leva só os campos da entidade (dinheiro em decimal, datas
/// yyyy-MM-dd, enums como texto) — sem navegações, sem <see cref="Recorrencia.GeradoAte"/> e sem PendenteEnvio.
/// </summary>
public static class ConversorRegistros
{
    public static class Tipos
    {
        public const string Lancamento = nameof(Domain.Entidades.Lancamento);
        public const string Recorrencia = nameof(Domain.Entidades.Recorrencia);
        public const string Categoria = nameof(Domain.Entidades.Categoria);
        public const string Usuario = nameof(Domain.Entidades.Usuario);
    }

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed record DadosLancamento(
        TipoLancamento Tipo, string Descricao, decimal Valor, Guid CategoriaId, DateOnly DataVencimento,
        StatusLancamento Status, DateOnly? DataPagamento, decimal? ValorPago, Guid? RecorrenciaId,
        int? NumeroParcela, string? Observacao, Guid UsuarioId, long VersaoPagamento);

    private sealed record DadosRecorrencia(
        TipoRecorrencia Tipo, TipoLancamento TipoLancamento, string Descricao, decimal Valor, Guid CategoriaId,
        DateOnly DataInicio, int DiaVencimento, DateOnly? DataFim, int? TotalParcelas, Guid? RecorrenciaOrigemId,
        Guid UsuarioId);

    private sealed record DadosCategoria(string Nome, TipoLancamento Tipo, string Cor, bool Ativa);

    private sealed record DadosUsuario(string Nome, bool Ativo);

    public static string TipoDe(EntidadeSincronizavel e) => e switch
    {
        Lancamento => Tipos.Lancamento,
        Recorrencia => Tipos.Recorrencia,
        Categoria => Tipos.Categoria,
        Usuario => Tipos.Usuario,
        _ => throw new ArgumentException($"Tipo não sincronizável: {e.GetType().Name}.", nameof(e))
    };

    public static RegistroDto ParaDto(EntidadeSincronizavel e)
    {
        var dados = e switch
        {
            Lancamento l => JsonSerializer.SerializeToElement(new DadosLancamento(
                l.Tipo, l.Descricao, l.Valor, l.CategoriaId, l.DataVencimento, l.Status, l.DataPagamento, l.ValorPago,
                l.RecorrenciaId, l.NumeroParcela, l.Observacao, l.UsuarioId, l.VersaoPagamento), Opcoes),
            Recorrencia r => JsonSerializer.SerializeToElement(new DadosRecorrencia(
                r.Tipo, r.TipoLancamento, r.Descricao, r.Valor, r.CategoriaId, r.DataInicio, r.DiaVencimento, r.DataFim,
                r.TotalParcelas, r.RecorrenciaOrigemId, r.UsuarioId), Opcoes),
            Categoria c => JsonSerializer.SerializeToElement(new DadosCategoria(c.Nome, c.Tipo, c.Cor, c.Ativa), Opcoes),
            Usuario u => JsonSerializer.SerializeToElement(new DadosUsuario(u.Nome, u.Ativo), Opcoes),
            _ => throw new ArgumentException($"Tipo não sincronizável: {e.GetType().Name}.", nameof(e))
        };
        return new RegistroDto(TipoDe(e), e.Id, e.Versao, ParaUtc(e.AlteradoEm), e.AlteradoPorDispositivo,
            e.Excluido, e.Gerado, e.Intencao, dados);
    }

    /// <summary>Cria a entidade descrita pelo DTO (PendenteEnvio falso; GeradoAte nulo).</summary>
    public static EntidadeSincronizavel Novo(RegistroDto d)
    {
        EntidadeSincronizavel e = d.Tipo switch
        {
            Tipos.Lancamento => new Lancamento(),
            Tipos.Recorrencia => new Recorrencia(),
            Tipos.Categoria => new Categoria(),
            Tipos.Usuario => new Usuario(),
            _ => throw new ArgumentException($"Tipo de registro desconhecido: {d.Tipo}.", nameof(d))
        };
        e.Id = d.Id;
        AplicarEm(d, e);
        return e;
    }

    /// <summary>
    /// Copia os carimbos (inclusive Versao) e os campos do DTO para <paramref name="destino"/>. Não toca em Id,
    /// PendenteEnvio nem em GeradoAte, que são locais.
    /// </summary>
    public static void AplicarEm(RegistroDto d, EntidadeSincronizavel destino)
    {
        if (d.Tipo != TipoDe(destino))
            throw new ArgumentException($"Registro {d.Tipo} não pode ser aplicado em {destino.GetType().Name}.", nameof(d));
        if (d.Id != destino.Id)
            throw new ArgumentException("O Id do registro difere do Id do destino.", nameof(d));

        switch (destino)
        {
            case Lancamento l:
            {
                var x = Ler<DadosLancamento>(d);
                l.Tipo = x.Tipo;
                l.Descricao = x.Descricao ?? "";
                l.Valor = x.Valor;
                l.CategoriaId = x.CategoriaId;
                l.DataVencimento = x.DataVencimento;
                l.Status = x.Status;
                l.DataPagamento = x.DataPagamento;
                l.ValorPago = x.ValorPago;
                l.RecorrenciaId = x.RecorrenciaId;
                l.NumeroParcela = x.NumeroParcela;
                l.Observacao = x.Observacao;
                l.UsuarioId = x.UsuarioId;
                l.VersaoPagamento = x.VersaoPagamento;
                break;
            }
            case Recorrencia r:
            {
                var x = Ler<DadosRecorrencia>(d);
                r.Tipo = x.Tipo;
                r.TipoLancamento = x.TipoLancamento;
                r.Descricao = x.Descricao ?? "";
                r.Valor = x.Valor;
                r.CategoriaId = x.CategoriaId;
                r.DataInicio = x.DataInicio;
                r.DiaVencimento = x.DiaVencimento;
                r.DataFim = x.DataFim;
                r.TotalParcelas = x.TotalParcelas;
                r.RecorrenciaOrigemId = x.RecorrenciaOrigemId;
                r.UsuarioId = x.UsuarioId;
                break;
            }
            case Categoria c:
            {
                var x = Ler<DadosCategoria>(d);
                c.Nome = x.Nome ?? "";
                c.Tipo = x.Tipo;
                c.Cor = x.Cor ?? "";
                c.Ativa = x.Ativa;
                break;
            }
            case Usuario u:
            {
                var x = Ler<DadosUsuario>(d);
                u.Nome = x.Nome ?? "";
                u.Ativo = x.Ativo;
                break;
            }
        }

        destino.Versao = d.Versao;
        destino.AlteradoEm = ParaUtc(d.AlteradoEm);
        destino.AlteradoPorDispositivo = d.AlteradoPorDispositivo;
        destino.Excluido = d.Excluido;
        destino.Gerado = d.Gerado;
        destino.Intencao = d.Intencao;
    }

    /// <summary>
    /// Carimbos são sempre UTC. Local (ex.: JSON com "-03:00" lido pelo System.Text.Json) é convertido;
    /// Unspecified (como o SQLite devolve) já está em UTC e só recebe o Kind.
    /// </summary>
    public static DateTime ParaUtc(DateTime d) => d.Kind switch
    {
        DateTimeKind.Local => d.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(d, DateTimeKind.Utc),
        _ => d
    };

    /// <summary>Status do lançamento descrito pelo DTO.</summary>
    public static StatusLancamento StatusDe(RegistroDto d) => Ler<DadosLancamento>(d).Status;

    private static T Ler<T>(RegistroDto d) =>
        d.Dados.Deserialize<T>(Opcoes) ?? throw new JsonException($"Dados ausentes no registro {d.Tipo} {d.Id}.");
}
