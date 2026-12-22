using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LojaRacao.Web.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class ClientesFiadoEEntregas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "venda_pagamento_check",
                table: "venda");

            migrationBuilder.AddColumn<long>(
                name: "cliente_id",
                table: "venda",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "conta_id",
                table: "caixa_mov",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cliente",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    nome = table.Column<string>(type: "text", nullable: false),
                    telefone = table.Column<string>(type: "text", nullable: true),
                    endereco = table.Column<string>(type: "text", nullable: true),
                    limite = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false, defaultValue: 0m),
                    ativo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cliente", x => x.id);
                    table.UniqueConstraint("AK_cliente_loja_id_id", x => new { x.loja_id, x.id });
                    table.CheckConstraint("cliente_limite_check", "limite >= 0");
                    table.ForeignKey(
                        name: "FK_cliente_loja_loja_id",
                        column: x => x.loja_id,
                        principalTable: "loja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "entrega",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    venda_id = table.Column<long>(type: "bigint", nullable: false),
                    endereco = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    saiu_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    entregue_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_entrega", x => x.id);
                    table.CheckConstraint("entrega_status_check", "status IN ('separar','em_rota','entregue','cancelada')");
                    table.ForeignKey(
                        name: "FK_entrega_venda_loja_id_venda_id",
                        columns: x => new { x.loja_id, x.venda_id },
                        principalTable: "venda",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "conta",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    tipo = table.Column<string>(type: "text", nullable: false),
                    cliente_id = table.Column<long>(type: "bigint", nullable: true),
                    fornecedor = table.Column<string>(type: "text", nullable: true),
                    venda_id = table.Column<long>(type: "bigint", nullable: true),
                    descricao = table.Column<string>(type: "text", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    vencimento = table.Column<DateOnly>(type: "date", nullable: false),
                    quitada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conta", x => x.id);
                    table.UniqueConstraint("AK_conta_loja_id_id", x => new { x.loja_id, x.id });
                    table.CheckConstraint("conta_tipo_check", "tipo IN ('pagar','receber')");
                    table.CheckConstraint("conta_valor_check", "valor > 0");
                    table.ForeignKey(
                        name: "FK_conta_cliente_loja_id_cliente_id",
                        columns: x => new { x.loja_id, x.cliente_id },
                        principalTable: "cliente",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_conta_loja_loja_id",
                        column: x => x.loja_id,
                        principalTable: "loja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_conta_venda_loja_id_venda_id",
                        columns: x => new { x.loja_id, x.venda_id },
                        principalTable: "venda",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pet",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    loja_id = table.Column<long>(type: "bigint", nullable: false),
                    cliente_id = table.Column<long>(type: "bigint", nullable: false),
                    nome = table.Column<string>(type: "text", nullable: false),
                    especie = table.Column<string>(type: "text", nullable: false),
                    produto_id = table.Column<long>(type: "bigint", nullable: true),
                    consumo_g_dia = table.Column<int>(type: "integer", nullable: true),
                    ultima_compra = table.Column<DateOnly>(type: "date", nullable: true),
                    ultima_qtd_g = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pet", x => x.id);
                    table.CheckConstraint("pet_consumo_g_dia_check", "consumo_g_dia > 0");
                    table.ForeignKey(
                        name: "FK_pet_cliente_loja_id_cliente_id",
                        columns: x => new { x.loja_id, x.cliente_id },
                        principalTable: "cliente",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pet_produto_loja_id_produto_id",
                        columns: x => new { x.loja_id, x.produto_id },
                        principalTable: "produto",
                        principalColumns: new[] { "loja_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_venda_loja_id_cliente_id",
                table: "venda",
                columns: new[] { "loja_id", "cliente_id" });

            migrationBuilder.AddCheckConstraint(
                name: "venda_cliente_check",
                table: "venda",
                sql: "pagamento NOT IN ('fiado','entrega') OR cliente_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "venda_pagamento_check",
                table: "venda",
                sql: "pagamento IN ('dinheiro','pix','cartao','fiado','entrega')");

            migrationBuilder.CreateIndex(
                name: "IX_caixa_mov_loja_id_conta_id",
                table: "caixa_mov",
                columns: new[] { "loja_id", "conta_id" });

            migrationBuilder.CreateIndex(
                name: "conta_aberta",
                table: "conta",
                columns: new[] { "loja_id", "tipo", "vencimento" },
                filter: "quitada_em IS NULL AND cancelada_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_conta_loja_id_cliente_id",
                table: "conta",
                columns: new[] { "loja_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "IX_conta_loja_id_venda_id",
                table: "conta",
                columns: new[] { "loja_id", "venda_id" });

            migrationBuilder.CreateIndex(
                name: "IX_entrega_loja_id_venda_id",
                table: "entrega",
                columns: new[] { "loja_id", "venda_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pet_loja_id_cliente_id",
                table: "pet",
                columns: new[] { "loja_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "IX_pet_loja_id_produto_id",
                table: "pet",
                columns: new[] { "loja_id", "produto_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_caixa_mov_conta_loja_id_conta_id",
                table: "caixa_mov",
                columns: new[] { "loja_id", "conta_id" },
                principalTable: "conta",
                principalColumns: new[] { "loja_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_venda_cliente_loja_id_cliente_id",
                table: "venda",
                columns: new[] { "loja_id", "cliente_id" },
                principalTable: "cliente",
                principalColumns: new[] { "loja_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_caixa_mov_conta_loja_id_conta_id",
                table: "caixa_mov");

            migrationBuilder.DropForeignKey(
                name: "FK_venda_cliente_loja_id_cliente_id",
                table: "venda");

            migrationBuilder.DropTable(
                name: "conta");

            migrationBuilder.DropTable(
                name: "entrega");

            migrationBuilder.DropTable(
                name: "pet");

            migrationBuilder.DropTable(
                name: "cliente");

            migrationBuilder.DropIndex(
                name: "IX_venda_loja_id_cliente_id",
                table: "venda");

            migrationBuilder.DropCheckConstraint(
                name: "venda_cliente_check",
                table: "venda");

            migrationBuilder.DropCheckConstraint(
                name: "venda_pagamento_check",
                table: "venda");

            migrationBuilder.DropIndex(
                name: "IX_caixa_mov_loja_id_conta_id",
                table: "caixa_mov");

            migrationBuilder.DropColumn(
                name: "cliente_id",
                table: "venda");

            migrationBuilder.DropColumn(
                name: "conta_id",
                table: "caixa_mov");

            migrationBuilder.AddCheckConstraint(
                name: "venda_pagamento_check",
                table: "venda",
                sql: "pagamento IN ('dinheiro','pix','cartao')");
        }
    }
}
