using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LojaRacao.Web.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class ProdutosEEstoque : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "produto",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    nome = table.Column<string>(type: "text", nullable: false),
                    categoria = table.Column<string>(type: "text", nullable: false),
                    unidade = table.Column<string>(type: "text", nullable: false),
                    preco = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    minimo = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    peso_g = table.Column<int>(type: "integer", nullable: true),
                    granel_id = table.Column<long>(type: "bigint", nullable: true),
                    ativo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_produto", x => x.id);
                    table.UniqueConstraint("AK_produto_loja_id_id", x => new { x.loja_id, x.id });
                    table.CheckConstraint("produto_minimo_check", "minimo >= 0");
                    table.CheckConstraint("produto_peso_g_check", "peso_g > 0");
                    table.CheckConstraint("produto_preco_check", "preco > 0");
                    table.CheckConstraint("produto_unidade_check", "unidade IN ('un','kg')");
                    table.ForeignKey(
                        name: "FK_produto_loja_loja_id",
                        column: x => x.loja_id,
                        principalTable: "loja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_produto_produto_loja_id_granel_id",
                        columns: x => new { x.loja_id, x.granel_id },
                        principalTable: "produto",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lote",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    produto_id = table.Column<long>(type: "bigint", nullable: false),
                    codigo = table.Column<string>(type: "text", nullable: false),
                    validade = table.Column<DateOnly>(type: "date", nullable: false),
                    custo = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    saldo = table.Column<int>(type: "integer", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lote", x => x.id);
                    table.UniqueConstraint("AK_lote_loja_id_id", x => new { x.loja_id, x.id });
                    table.CheckConstraint("lote_custo_check", "custo >= 0");
                    table.CheckConstraint("lote_saldo_check", "saldo >= 0");
                    table.ForeignKey(
                        name: "FK_lote_produto_loja_id_produto_id",
                        columns: x => new { x.loja_id, x.produto_id },
                        principalTable: "produto",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "estoque_mov",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    lote_id = table.Column<long>(type: "bigint", nullable: false),
                    tipo = table.Column<string>(type: "text", nullable: false),
                    quantidade = table.Column<int>(type: "integer", nullable: false),
                    motivo = table.Column<string>(type: "text", nullable: true),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_estoque_mov", x => x.id);
                    table.CheckConstraint("estoque_mov_quantidade_check", "quantidade <> 0");
                    table.CheckConstraint("estoque_mov_tipo_check", "tipo IN ('entrada','venda','baixa','abertura','estorno')");
                    table.ForeignKey(
                        name: "FK_estoque_mov_lote_loja_id_lote_id",
                        columns: x => new { x.loja_id, x.lote_id },
                        principalTable: "lote",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_estoque_mov_usuario_loja_id_usuario_id",
                        columns: x => new { x.loja_id, x.usuario_id },
                        principalTable: "usuario",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "estoque_mov_lote",
                table: "estoque_mov",
                columns: new[] { "loja_id", "lote_id" });

            migrationBuilder.CreateIndex(
                name: "IX_estoque_mov_loja_id_usuario_id",
                table: "estoque_mov",
                columns: new[] { "loja_id", "usuario_id" });

            migrationBuilder.CreateIndex(
                name: "lote_validade",
                table: "lote",
                columns: new[] { "loja_id", "produto_id", "validade", "id" },
                filter: "saldo > 0");

            migrationBuilder.CreateIndex(
                name: "IX_produto_loja_id_granel_id",
                table: "produto",
                columns: new[] { "loja_id", "granel_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "estoque_mov");

            migrationBuilder.DropTable(
                name: "lote");

            migrationBuilder.DropTable(
                name: "produto");
        }
    }
}
