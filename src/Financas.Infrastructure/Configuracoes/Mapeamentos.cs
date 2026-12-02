using Financas.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Financas.Infrastructure.Configuracoes;

public class CategoriaConfig : IEntityTypeConfiguration<Categoria>
{
    public void Configure(EntityTypeBuilder<Categoria> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Nome).IsRequired().HasMaxLength(100);
        b.Property(x => x.Cor).IsRequired().HasMaxLength(9);
        b.ConfigurarSincronizacao();
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
    }
}

public class LancamentoConfig : IEntityTypeConfiguration<Lancamento>
{
    public void Configure(EntityTypeBuilder<Lancamento> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Descricao).IsRequired().HasMaxLength(200);
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Valor).HasConversion<CentavosConverter>();
        b.Property(x => x.ValorPago).HasConversion<CentavosConverter>();
        b.HasOne(x => x.Categoria).WithMany().HasForeignKey(x => x.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Recorrencia).WithMany().HasForeignKey(x => x.RecorrenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.DataVencimento);
        b.HasIndex(x => x.RecorrenciaId);
        b.HasIndex(x => x.CategoriaId);
        b.ConfigurarSincronizacao();
        b.HasQueryFilter(x => !x.Excluido);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class RecorrenciaConfig : IEntityTypeConfiguration<Recorrencia>
{
    public void Configure(EntityTypeBuilder<Recorrencia> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Descricao).IsRequired().HasMaxLength(200);
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.TipoLancamento).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Valor).HasConversion<CentavosConverter>();
        b.HasOne<Categoria>().WithMany().HasForeignKey(x => x.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        b.ConfigurarSincronizacao();
        b.HasQueryFilter(x => !x.Excluido);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PainelGraficoConfig : IEntityTypeConfiguration<PainelGrafico>
{
    public void Configure(EntityTypeBuilder<PainelGrafico> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.TipoGrafico).HasConversion<string>().HasMaxLength(50);
        b.Property(x => x.Tamanho).HasConversion<string>().HasMaxLength(20);
    }
}

public class ConfiguracaoConfig : IEntityTypeConfiguration<Configuracao>
{
    public void Configure(EntityTypeBuilder<Configuracao> b)
    {
        b.HasKey(x => x.Chave);
        b.Property(x => x.Chave).HasMaxLength(100);
        b.Property(x => x.Valor).IsRequired();
    }
}

public class UsuarioConfig : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Nome).IsRequired().HasMaxLength(100);
        b.ConfigurarSincronizacao();
    }
}

public class DispositivoConfig : IEntityTypeConfiguration<Dispositivo>
{
    public void Configure(EntityTypeBuilder<Dispositivo> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Nome).IsRequired().HasMaxLength(100);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal static class SincronizacaoConfigExtensoes
{
    /// <summary>Mapeia o enum de intenção e o índice de versão das entidades sincronizáveis.</summary>
    public static void ConfigurarSincronizacao<T>(this EntityTypeBuilder<T> b) where T : EntidadeSincronizavel
    {
        b.Property(x => x.Intencao).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => x.Versao);
    }
}
