using Financas.Application.Painel;
using Financas.Domain;
using Financas.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Financas.Infrastructure;

public static class SeedDados
{
    public static async Task AplicarAsync(FinancasDbContext db, PapelBanco papel)
    {
        // Categorias e usuários só nascem no PC; o celular os recebe na sincronização.
        if (papel == PapelBanco.Pc)
        {
            if (!await db.Categorias.AnyAsync())
                db.Categorias.AddRange(
                D("Moradia", "#E57373"), D("Mercado", "#81C784"), D("Transporte", "#64B5F6"),
                D("Saúde", "#F06292"), D("Educação", "#BA68C8"), D("Lazer", "#FFB74D"),
                D("Contas", "#4DB6AC"), D("Assinaturas", "#7986CB"), D("Outros", "#A1887F"),
                R("Salário", "#2E7D32"), R("Freelance", "#00897B"), R("Rendimentos", "#1E88E5"),
                R("Outros", "#8D6E63"));
            if (!await db.Usuarios.AnyAsync())
                db.Usuarios.Add(new Usuario { Id = Guid.NewGuid(), Nome = "" }); // o nome é preenchido na primeira execução
        }
        if (!await db.Painel.AnyAsync())
            db.Painel.AddRange(PainelPadrao.Criar());
        await db.SaveChangesAsync();
    }

    private static Categoria D(string nome, string cor) => new() { Id = Guid.NewGuid(), Nome = nome, Cor = cor, Tipo = TipoLancamento.Despesa };
    private static Categoria R(string nome, string cor) => new() { Id = Guid.NewGuid(), Nome = nome, Cor = cor, Tipo = TipoLancamento.Recebimento };
}
