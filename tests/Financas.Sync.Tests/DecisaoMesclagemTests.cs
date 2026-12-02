using System.Text.Json;
using Financas.Application.Sincronizacao;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Sync.Tests;

public class DecisaoMesclagemTests
{
    private static readonly DateTime Base = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Celular = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid Pc = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    private const StatusLancamento Pend = StatusLancamento.Pendente;
    private const StatusLancamento Pago = StatusLancamento.Pago;
    private const IntencaoAlteracao Normal = IntencaoAlteracao.Normal;
    private const IntencaoAlteracao Lote = IntencaoAlteracao.EdicaoEmLote;
    private const IntencaoAlteracao ExcLote = IntencaoAlteracao.ExclusaoEmLote;
    private const IntencaoAlteracao Estorno = IntencaoAlteracao.Estorno;

    private static Lancamento Lanc(Guid id, StatusLancamento status, bool excluido, IntencaoAlteracao intencao,
        long versao, long versaoPagamento, int minutos, Guid dispositivo, bool gerado = false) => new()
    {
        Id = id,
        Tipo = TipoLancamento.Despesa,
        Descricao = "Luz",
        Valor = 100m,
        CategoriaId = Guid.NewGuid(),
        UsuarioId = Guid.NewGuid(),
        DataVencimento = new DateOnly(2026, 12, 10),
        Status = status,
        DataPagamento = status == Pago ? new DateOnly(2026, 12, 10) : null,
        ValorPago = status == Pago ? 100m : null,
        Excluido = excluido,
        Intencao = intencao,
        Versao = versao,
        VersaoPagamento = versaoPagamento,
        AlteradoEm = Base.AddMinutes(minutos),
        AlteradoPorDispositivo = dispositivo,
        Gerado = gerado
    };

    [Fact]
    public void LocalNulo_Aplica()
    {
        var rec = ConversorRegistros.ParaDto(Lanc(Guid.NewGuid(), Pend, false, Normal, 0, 0, 0, Celular, gerado: true));
        Assert.True(DecisaoMesclagem.Aplicar(rec, null));
    }

    [Theory]
    // recebido gerado, local existe → não aplica (mesmo mais novo)
    [InlineData(Pend, false, Normal, 5, 0, 0, /*rec*/ Pend, false, Normal, 5, true, 10, false)]
    // ambos pendentes: recebido mais novo → aplica; mais velho → não; empate de horário decide pelo dispositivo
    [InlineData(Pend, false, Normal, 5, 0, 0, /*rec*/ Pend, false, Normal, 5, false, 10, true)]
    [InlineData(Pend, false, Normal, 5, 0, 10, /*rec*/ Pend, false, Normal, 5, false, 0, false)]
    [InlineData(Pend, false, Normal, 5, 0, 0, /*rec*/ Pend, false, Normal, 5, false, 0, true)] // Celular (c1) > Pc (a1)
    // local pago, recebido pendente por EdicaoEmLote mais novo → NÃO aplica (baixa sobrevive)
    [InlineData(Pago, false, Normal, 7, 7, 0, /*rec*/ Pend, false, Lote, 7, false, 10, false)]
    // local pago, recebido excluído por ExclusaoEmLote mais novo → NÃO aplica
    [InlineData(Pago, false, Normal, 7, 7, 0, /*rec*/ Pend, true, ExcLote, 7, false, 10, false)]
    // local pago, recebido Estorno com Versao >= VersaoPagamento e mais novo → aplica
    [InlineData(Pago, false, Normal, 9, 7, 0, /*rec*/ Pend, false, Estorno, 7, false, 10, true)]
    // local pago, recebido Exclusao (do item) com Versao >= VersaoPagamento e mais novo → aplica
    [InlineData(Pago, false, Normal, 9, 7, 0, /*rec*/ Pend, true, IntencaoAlteracao.Exclusao, 8, false, 10, true)]
    // local pago, recebido Estorno com Versao < VersaoPagamento → não aplica
    [InlineData(Pago, false, Normal, 9, 7, 0, /*rec*/ Pend, false, Estorno, 6, false, 10, false)]
    // local pago, recebido Estorno com Versao ok mas mais velho → não aplica
    [InlineData(Pago, false, Normal, 9, 7, 10, /*rec*/ Pend, false, Estorno, 7, false, 0, false)]
    // recebido pago, local pendente por EdicaoEmLote mais novo → aplica (baixa sobrevive)
    [InlineData(Pend, false, Lote, 9, 0, 10, /*rec*/ Pago, false, Normal, 5, false, 0, true)]
    // recebido pago, local excluído por ExclusaoEmLote → aplica
    [InlineData(Pend, true, ExcLote, 9, 0, 10, /*rec*/ Pago, false, Normal, 5, false, 0, true)]
    // recebido pago, local Estorno com Versao > recebido.Versao e local mais novo → não aplica
    [InlineData(Pend, false, Estorno, 9, 7, 10, /*rec*/ Pago, false, Normal, 7, false, 0, false)]
    // recebido pago, local Estorno com Versao > recebido.Versao mas recebido mais novo → aplica
    [InlineData(Pend, false, Estorno, 9, 7, 0, /*rec*/ Pago, false, Normal, 7, false, 10, true)]
    // recebido pago, local Estorno baseado numa versão que o recebido já conhecia → aplica (novo pagamento)
    [InlineData(Pend, false, Estorno, 9, 7, 10, /*rec*/ Pago, false, Normal, 9, false, 0, true)]
    // ambos pagos: vence o mais recente
    [InlineData(Pago, false, Normal, 9, 7, 0, /*rec*/ Pago, false, Normal, 9, false, 10, true)]
    [InlineData(Pago, false, Normal, 9, 7, 10, /*rec*/ Pago, false, Normal, 9, false, 0, false)]
    public void Decidir(
        StatusLancamento locStatus, bool locExcluido, IntencaoAlteracao locIntencao, long locVersao, long locVersaoPagamento, int locMinutos,
        StatusLancamento recStatus, bool recExcluido, IntencaoAlteracao recIntencao, long recVersao, bool recGerado, int recMinutos,
        bool esperado)
    {
        var id = Guid.NewGuid();
        var local = Lanc(id, locStatus, locExcluido, locIntencao, locVersao, locVersaoPagamento, locMinutos, Pc);
        var recebido = ConversorRegistros.ParaDto(
            Lanc(id, recStatus, recExcluido, recIntencao, recVersao, 0, recMinutos, Celular, recGerado));

        Assert.Equal(esperado, DecisaoMesclagem.Aplicar(recebido, local));
    }

    [Fact]
    public void LocalGeradoNuncaEditado_PerdeParaEdicaoReal_MesmoComRelogioAdiantado()
    {
        var id = Guid.NewGuid();
        // A ocorrência gerada no PC ficou com um carimbo "do futuro" (relógio do PC adiantado).
        var local = Lanc(id, Pend, false, Normal, 5, 0, 60, Pc, gerado: true);
        var editado = ConversorRegistros.ParaDto(Lanc(id, Pend, false, Normal, 5, 0, 0, Celular));
        Assert.True(DecisaoMesclagem.Aplicar(editado, local));

        // Outra cópia gerada (não é edição real) continua não vencendo.
        var gerado = ConversorRegistros.ParaDto(Lanc(id, Pend, false, Normal, 5, 0, 90, Celular, gerado: true));
        Assert.False(DecisaoMesclagem.Aplicar(gerado, local));
    }

    [Fact]
    public void LocalGerado_EdicaoRealMaisVelhaQueAlteracaoNaoGerada_SegueUltimoVence()
    {
        var id = Guid.NewGuid();
        var local = Lanc(id, Pend, false, Normal, 5, 0, 60, Pc); // editado de verdade (Gerado falso)
        var editado = ConversorRegistros.ParaDto(Lanc(id, Pend, false, Normal, 5, 0, 0, Celular));
        Assert.False(DecisaoMesclagem.Aplicar(editado, local));
    }

    [Theory]
    [InlineData(10, 0, true)]
    [InlineData(0, 10, false)]
    public void OutrosTipos_SoMaisRecente(int recMinutos, int locMinutos, bool esperado)
    {
        var id = Guid.NewGuid();
        var local = new Recorrencia { Id = id, Descricao = "Aluguel", AlteradoEm = Base.AddMinutes(locMinutos), AlteradoPorDispositivo = Pc };
        var rec = new Recorrencia { Id = id, Descricao = "Aluguel 2", AlteradoEm = Base.AddMinutes(recMinutos), AlteradoPorDispositivo = Celular, Gerado = true };
        Assert.Equal(esperado, DecisaoMesclagem.Aplicar(ConversorRegistros.ParaDto(rec), local));
    }

    [Fact]
    public void Conversor_DadosSoComCamposPropriosEFormatos()
    {
        var l = Lanc(Guid.NewGuid(), Pago, false, Normal, 3, 3, 0, Celular);
        l.Valor = 1234.56m;
        l.Categoria = new Categoria { Nome = "não vai" };
        var d = ConversorRegistros.ParaDto(l);

        Assert.Equal("Lancamento", d.Tipo);
        Assert.Equal(l.Id, d.Id);
        Assert.Equal(3, d.Versao);
        Assert.Equal(JsonValueKind.Number, d.Dados.GetProperty("Valor").ValueKind);
        Assert.Equal(1234.56m, d.Dados.GetProperty("Valor").GetDecimal());
        Assert.Equal("2026-12-10", d.Dados.GetProperty("DataVencimento").GetString());
        Assert.Equal("Pago", d.Dados.GetProperty("Status").GetString());
        Assert.Equal("Despesa", d.Dados.GetProperty("Tipo").GetString());
        var nomes = d.Dados.EnumerateObject().Select(p => p.Name).ToHashSet();
        foreach (var proibido in new[] { "Id", "AlteradoEm", "Versao", "Excluido", "Gerado", "PendenteEnvio", "Intencao", "Categoria", "Recorrencia", "AlteradoPorDispositivo" })
            Assert.DoesNotContain(proibido, nomes);

        var volta = (Lancamento)ConversorRegistros.Novo(d);
        Assert.Equal(l.Id, volta.Id);
        Assert.Equal(l.Valor, volta.Valor);
        Assert.Equal(l.Status, volta.Status);
        Assert.Equal(l.DataPagamento, volta.DataPagamento);
        Assert.Equal(l.AlteradoEm, volta.AlteradoEm);
        Assert.Equal(l.AlteradoPorDispositivo, volta.AlteradoPorDispositivo);
        Assert.Equal(l.CategoriaId, volta.CategoriaId);
        Assert.False(volta.PendenteEnvio);
    }

    [Fact]
    public void Conversor_CarimbosSempreEmUtc()
    {
        var instante = new DateTime(2026, 12, 1, 12, 30, 0, DateTimeKind.Utc);
        var l = Lanc(Guid.NewGuid(), Pend, false, Normal, 0, 0, 0, Celular);

        // DTO com fuso "-03:00" (Kind = Local depois do System.Text.Json): grava o instante em UTC.
        var comFuso = ConversorRegistros.ParaDto(l) with
        {
            AlteradoEm = JsonSerializer.Deserialize<DateTime>("\"2026-12-01T09:30:00-03:00\"")
        };
        Assert.Equal(DateTimeKind.Local, comFuso.AlteradoEm.Kind);
        var novo = ConversorRegistros.Novo(comFuso);
        Assert.Equal(DateTimeKind.Utc, novo.AlteradoEm.Kind);
        Assert.Equal(instante, novo.AlteradoEm);

        // Unspecified (como o SQLite devolve) já é UTC: só recebe o Kind, no AplicarEm e no ParaDto.
        var semKind = comFuso with { AlteradoEm = DateTime.SpecifyKind(instante, DateTimeKind.Unspecified) };
        ConversorRegistros.AplicarEm(semKind, l);
        Assert.Equal(DateTimeKind.Utc, l.AlteradoEm.Kind);
        Assert.Equal(instante, l.AlteradoEm);

        l.AlteradoEm = DateTime.SpecifyKind(instante, DateTimeKind.Unspecified);
        var dto = ConversorRegistros.ParaDto(l);
        Assert.Equal(DateTimeKind.Utc, dto.AlteradoEm.Kind);
        Assert.Equal(instante, dto.AlteradoEm);
    }

    [Fact]
    public void Conversor_RecorrenciaSemGeradoAte_AplicarPreservaGeradoAteLocal()
    {
        var r = new Recorrencia { Id = Guid.NewGuid(), Descricao = "Aluguel", Valor = 1500m, DataInicio = new DateOnly(2026, 1, 5), DiaVencimento = 5, GeradoAte = new DateOnly(2027, 1, 5) };
        var d = ConversorRegistros.ParaDto(r);
        Assert.False(d.Dados.TryGetProperty("GeradoAte", out _));

        var local = new Recorrencia { Id = r.Id, GeradoAte = new DateOnly(2027, 6, 5) };
        ConversorRegistros.AplicarEm(d, local);
        Assert.Equal(new DateOnly(2027, 6, 5), local.GeradoAte);
        Assert.Equal("Aluguel", local.Descricao);
        Assert.Equal(1500m, local.Valor);
    }
}
