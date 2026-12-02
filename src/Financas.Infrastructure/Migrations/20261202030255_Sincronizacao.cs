using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Financas.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <remarks>
    /// Não converte dados: as tabelas antigas viram V1_* (copiadas para o esquema Guid na Tarefa 3) e o
    /// esquema novo é criado vazio. Painel e Configuracoes não mudam.
    /// </remarks>
    public partial class Sincronizacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Os nomes de índice são globais no SQLite e sobrevivem ao RenameTable: precisam sair antes.
            migrationBuilder.DropIndex(name: "IX_Lancamentos_CategoriaId", table: "Lancamentos");
            migrationBuilder.DropIndex(name: "IX_Lancamentos_DataVencimento", table: "Lancamentos");
            migrationBuilder.DropIndex(name: "IX_Lancamentos_RecorrenciaId", table: "Lancamentos");
            migrationBuilder.DropIndex(name: "IX_Recorrencias_CategoriaId", table: "Recorrencias");

            migrationBuilder.RenameTable(name: "Lancamentos", newName: "V1_Lancamentos");
            migrationBuilder.RenameTable(name: "Recorrencias", newName: "V1_Recorrencias");
            migrationBuilder.RenameTable(name: "Categorias", newName: "V1_Categorias");

            migrationBuilder.CreateTable(
                name: "Usuarios",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Ativo = table.Column<bool>(type: "INTEGER", nullable: false),
                    AlteradoEm = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AlteradoPorDispositivo = table.Column<Guid>(type: "TEXT", nullable: true),
                    Excluido = table.Column<bool>(type: "INTEGER", nullable: false),
                    Versao = table.Column<long>(type: "INTEGER", nullable: false),
                    Gerado = table.Column<bool>(type: "INTEGER", nullable: false),
                    PendenteEnvio = table.Column<bool>(type: "INTEGER", nullable: false),
                    Intencao = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Usuarios", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Categorias",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Tipo = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Cor = table.Column<string>(type: "TEXT", maxLength: 9, nullable: false),
                    Ativa = table.Column<bool>(type: "INTEGER", nullable: false),
                    AlteradoEm = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AlteradoPorDispositivo = table.Column<Guid>(type: "TEXT", nullable: true),
                    Excluido = table.Column<bool>(type: "INTEGER", nullable: false),
                    Versao = table.Column<long>(type: "INTEGER", nullable: false),
                    Gerado = table.Column<bool>(type: "INTEGER", nullable: false),
                    PendenteEnvio = table.Column<bool>(type: "INTEGER", nullable: false),
                    Intencao = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Categorias", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Recorrencias",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Tipo = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    TipoLancamento = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Descricao = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Valor = table.Column<long>(type: "INTEGER", nullable: false),
                    CategoriaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DataInicio = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    DiaVencimento = table.Column<int>(type: "INTEGER", nullable: false),
                    DataFim = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    TotalParcelas = table.Column<int>(type: "INTEGER", nullable: true),
                    GeradoAte = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    RecorrenciaOrigemId = table.Column<Guid>(type: "TEXT", nullable: true),
                    UsuarioId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AlteradoEm = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AlteradoPorDispositivo = table.Column<Guid>(type: "TEXT", nullable: true),
                    Excluido = table.Column<bool>(type: "INTEGER", nullable: false),
                    Versao = table.Column<long>(type: "INTEGER", nullable: false),
                    Gerado = table.Column<bool>(type: "INTEGER", nullable: false),
                    PendenteEnvio = table.Column<bool>(type: "INTEGER", nullable: false),
                    Intencao = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recorrencias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recorrencias_Categorias_CategoriaId",
                        column: x => x.CategoriaId,
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Recorrencias_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Lancamentos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Tipo = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Descricao = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Valor = table.Column<long>(type: "INTEGER", nullable: false),
                    CategoriaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DataVencimento = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    DataPagamento = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    ValorPago = table.Column<long>(type: "INTEGER", nullable: true),
                    RecorrenciaId = table.Column<Guid>(type: "TEXT", nullable: true),
                    NumeroParcela = table.Column<int>(type: "INTEGER", nullable: true),
                    Observacao = table.Column<string>(type: "TEXT", nullable: true),
                    UsuarioId = table.Column<Guid>(type: "TEXT", nullable: false),
                    VersaoPagamento = table.Column<long>(type: "INTEGER", nullable: false),
                    AlteradoEm = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AlteradoPorDispositivo = table.Column<Guid>(type: "TEXT", nullable: true),
                    Excluido = table.Column<bool>(type: "INTEGER", nullable: false),
                    Versao = table.Column<long>(type: "INTEGER", nullable: false),
                    Gerado = table.Column<bool>(type: "INTEGER", nullable: false),
                    PendenteEnvio = table.Column<bool>(type: "INTEGER", nullable: false),
                    Intencao = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Lancamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Lancamentos_Categorias_CategoriaId",
                        column: x => x.CategoriaId,
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Lancamentos_Recorrencias_RecorrenciaId",
                        column: x => x.RecorrenciaId,
                        principalTable: "Recorrencias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Lancamentos_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Dispositivos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    VinculadoEm = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UltimaSincronizacao = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Revogado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Dispositivos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Dispositivos_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(name: "IX_Lancamentos_CategoriaId", table: "Lancamentos", column: "CategoriaId");
            migrationBuilder.CreateIndex(name: "IX_Lancamentos_DataVencimento", table: "Lancamentos", column: "DataVencimento");
            migrationBuilder.CreateIndex(name: "IX_Lancamentos_RecorrenciaId", table: "Lancamentos", column: "RecorrenciaId");
            migrationBuilder.CreateIndex(name: "IX_Lancamentos_UsuarioId", table: "Lancamentos", column: "UsuarioId");
            migrationBuilder.CreateIndex(name: "IX_Lancamentos_Versao", table: "Lancamentos", column: "Versao");
            migrationBuilder.CreateIndex(name: "IX_Recorrencias_CategoriaId", table: "Recorrencias", column: "CategoriaId");
            migrationBuilder.CreateIndex(name: "IX_Recorrencias_UsuarioId", table: "Recorrencias", column: "UsuarioId");
            migrationBuilder.CreateIndex(name: "IX_Recorrencias_Versao", table: "Recorrencias", column: "Versao");
            migrationBuilder.CreateIndex(name: "IX_Categorias_Versao", table: "Categorias", column: "Versao");
            migrationBuilder.CreateIndex(name: "IX_Usuarios_Versao", table: "Usuarios", column: "Versao");
            migrationBuilder.CreateIndex(name: "IX_Dispositivos_UsuarioId", table: "Dispositivos", column: "UsuarioId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
            => throw new NotSupportedException("A migração Sincronizacao não pode ser revertida.");
    }
}
