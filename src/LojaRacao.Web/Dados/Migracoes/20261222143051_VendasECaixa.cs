using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LojaRacao.Web.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class VendasECaixa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "venda_item_id",
                table: "estoque_mov",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "caixa",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    aberto_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    aberto_por = table.Column<long>(type: "bigint", nullable: false),
                    inicial = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    fechado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fechado_por = table.Column<long>(type: "bigint", nullable: true),
                    esperado = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    contado = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_caixa", x => x.id);
                    table.UniqueConstraint("AK_caixa_loja_id_id", x => new { x.loja_id, x.id });
                    table.CheckConstraint("caixa_inicial_check", "inicial >= 0");
                    table.ForeignKey(
                        name: "FK_caixa_loja_loja_id",
                        column: x => x.loja_id,
                        principalTable: "loja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_caixa_usuario_loja_id_aberto_por",
                        columns: x => new { x.loja_id, x.aberto_por },
                        principalTable: "usuario",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_caixa_usuario_loja_id_fechado_por",
                        columns: x => new { x.loja_id, x.fechado_por },
                        principalTable: "usuario",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "venda",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    chave = table.Column<Guid>(type: "uuid", nullable: false),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    caixa_id = table.Column<long>(type: "bigint", nullable: false),
                    desconto = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false, defaultValue: 0m),
                    total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    pagamento = table.Column<string>(type: "text", nullable: false),
                    estornada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    estorno_motivo = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_venda", x => x.id);
                    table.UniqueConstraint("AK_venda_loja_id_id", x => new { x.loja_id, x.id });
                    table.CheckConstraint("venda_desconto_check", "desconto >= 0");
                    table.CheckConstraint("venda_pagamento_check", "pagamento IN ('dinheiro','pix','cartao')");
                    table.CheckConstraint("venda_total_check", "total >= 0");
                    table.ForeignKey(
                        name: "FK_venda_caixa_loja_id_caixa_id",
                        columns: x => new { x.loja_id, x.caixa_id },
                        principalTable: "caixa",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_venda_usuario_loja_id_usuario_id",
                        columns: x => new { x.loja_id, x.usuario_id },
                        principalTable: "usuario",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "caixa_mov",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    caixa_id = table.Column<long>(type: "bigint", nullable: false),
                    meio = table.Column<string>(type: "text", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    descricao = table.Column<string>(type: "text", nullable: false),
                    venda_id = table.Column<long>(type: "bigint", nullable: true),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_caixa_mov", x => x.id);
                    table.CheckConstraint("caixa_mov_meio_check", "meio IN ('dinheiro','pix','cartao')");
                    table.CheckConstraint("caixa_mov_valor_check", "valor <> 0");
                    table.ForeignKey(
                        name: "FK_caixa_mov_caixa_loja_id_caixa_id",
                        columns: x => new { x.loja_id, x.caixa_id },
                        principalTable: "caixa",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_caixa_mov_usuario_loja_id_usuario_id",
                        columns: x => new { x.loja_id, x.usuario_id },
                        principalTable: "usuario",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_caixa_mov_venda_loja_id_venda_id",
                        columns: x => new { x.loja_id, x.venda_id },
                        principalTable: "venda",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "venda_item",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    venda_id = table.Column<long>(type: "bigint", nullable: false),
                    produto_id = table.Column<long>(type: "bigint", nullable: false),
                    quantidade = table.Column<int>(type: "integer", nullable: false),
                    preco = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    custo_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_venda_item", x => x.id);
                    table.UniqueConstraint("AK_venda_item_loja_id_id", x => new { x.loja_id, x.id });
                    table.CheckConstraint("venda_item_quantidade_check", "quantidade > 0");
                    table.ForeignKey(
                        name: "FK_venda_item_produto_loja_id_produto_id",
                        columns: x => new { x.loja_id, x.produto_id },
                        principalTable: "produto",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_venda_item_venda_loja_id_venda_id",
                        columns: x => new { x.loja_id, x.venda_id },
                        principalTable: "venda",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_estoque_mov_loja_id_venda_item_id",
                table: "estoque_mov",
                columns: new[] { "loja_id", "venda_item_id" });

            migrationBuilder.CreateIndex(
                name: "IX_caixa_loja_id_aberto_por",
                table: "caixa",
                columns: new[] { "loja_id", "aberto_por" });

            migrationBuilder.CreateIndex(
                name: "IX_caixa_loja_id_fechado_por",
                table: "caixa",
                columns: new[] { "loja_id", "fechado_por" });

            migrationBuilder.CreateIndex(
                name: "um_caixa_aberto",
                table: "caixa",
                column: "loja_id",
                unique: true,
                filter: "fechado_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "caixa_mov_caixa",
                table: "caixa_mov",
                columns: new[] { "loja_id", "caixa_id" });

            migrationBuilder.CreateIndex(
                name: "IX_caixa_mov_loja_id_usuario_id",
                table: "caixa_mov",
                columns: new[] { "loja_id", "usuario_id" });

            migrationBuilder.CreateIndex(
                name: "IX_caixa_mov_loja_id_venda_id",
                table: "caixa_mov",
                columns: new[] { "loja_id", "venda_id" });

            migrationBuilder.CreateIndex(
                name: "IX_venda_loja_id_caixa_id",
                table: "venda",
                columns: new[] { "loja_id", "caixa_id" });

            migrationBuilder.CreateIndex(
                name: "IX_venda_loja_id_usuario_id",
                table: "venda",
                columns: new[] { "loja_id", "usuario_id" });

            migrationBuilder.CreateIndex(
                name: "venda_chave",
                table: "venda",
                columns: new[] { "loja_id", "chave" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "venda_data",
                table: "venda",
                columns: new[] { "loja_id", "criada_em" });

            migrationBuilder.CreateIndex(
                name: "IX_venda_item_loja_id_produto_id",
                table: "venda_item",
                columns: new[] { "loja_id", "produto_id" });

            migrationBuilder.CreateIndex(
                name: "venda_item_venda",
                table: "venda_item",
                columns: new[] { "loja_id", "venda_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_estoque_mov_venda_item_loja_id_venda_item_id",
                table: "estoque_mov",
                columns: new[] { "loja_id", "venda_item_id" },
                principalTable: "venda_item",
                principalColumns: new[] { "loja_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_estoque_mov_venda_item_loja_id_venda_item_id",
                table: "estoque_mov");

            migrationBuilder.DropTable(
                name: "caixa_mov");

            migrationBuilder.DropTable(
                name: "venda_item");

            migrationBuilder.DropTable(
                name: "venda");

            migrationBuilder.DropTable(
                name: "caixa");

            migrationBuilder.DropIndex(
                name: "IX_estoque_mov_loja_id_venda_item_id",
                table: "estoque_mov");

            migrationBuilder.DropColumn(
                name: "venda_item_id",
                table: "estoque_mov");
        }
    }
}
