using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Dados;

public partial class LojaContexto
{
    public const string IndiceDoCaixaAberto = "um_caixa_aberto";
    public const string ChaveDaVenda = "venda_chave";

    public DbSet<CaixaDaLoja> Caixas => Set<CaixaDaLoja>();
    public DbSet<Venda> Vendas => Set<Venda>();
    public DbSet<VendaItem> ItensDeVenda => Set<VendaItem>();
    public DbSet<MovimentoDeCaixa> MovimentosDeCaixa => Set<MovimentoDeCaixa>();

    private void ConfigurarVendas(ModelBuilder modelo)
    {
        modelo.Entity<CaixaDaLoja>(e =>
        {
            e.ToTable("caixa", t => t.HasCheckConstraint("caixa_inicial_check", "inicial >= 0"));
            e.Property(c => c.Id).UseIdentityAlwaysColumn();
            e.Property(c => c.AbertoEm).HasDefaultValueSql("now()");
            e.Property(c => c.Inicial).HasPrecision(12, 2);
            e.Property(c => c.Esperado).HasPrecision(12, 2);
            e.Property(c => c.Contado).HasPrecision(12, 2);
            e.HasAlternateKey(c => new { c.LojaId, c.Id });
            e.HasOne<Loja>().WithMany().HasForeignKey(c => c.LojaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Usuario>().WithMany().HasForeignKey(c => new { c.LojaId, c.AbertoPor })
                .HasPrincipalKey(u => new { u.LojaId, u.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Usuario>().WithMany().HasForeignKey(c => new { c.LojaId, c.FechadoPor })
                .HasPrincipalKey(u => new { u.LojaId, u.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(c => c.LojaId).IsUnique().HasFilter("fechado_em IS NULL").HasDatabaseName(IndiceDoCaixaAberto);
            e.HasQueryFilter(c => c.LojaId == LojaId);
        });

        modelo.Entity<Venda>(e =>
        {
            e.ToTable("venda", t =>
            {
                t.HasCheckConstraint("venda_desconto_check", "desconto >= 0");
                t.HasCheckConstraint("venda_total_check", "total >= 0");
                t.HasCheckConstraint("venda_pagamento_check", "pagamento IN ('dinheiro','pix','cartao','fiado','entrega')");
                t.HasCheckConstraint("venda_cliente_check", "pagamento NOT IN ('fiado','entrega') OR cliente_id IS NOT NULL");
            });
            e.Property(v => v.Id).UseIdentityAlwaysColumn();
            e.Property(v => v.CriadaEm).HasDefaultValueSql("now()");
            e.Property(v => v.Desconto).HasPrecision(12, 2).HasDefaultValue(0m);
            e.Property(v => v.Total).HasPrecision(12, 2);
            e.HasAlternateKey(v => new { v.LojaId, v.Id });
            e.HasIndex(v => new { v.LojaId, v.Chave }).IsUnique().HasDatabaseName(ChaveDaVenda);
            e.HasIndex(v => new { v.LojaId, v.CriadaEm }).HasDatabaseName("venda_data");
            e.HasOne<Usuario>().WithMany().HasForeignKey(v => new { v.LojaId, v.UsuarioId })
                .HasPrincipalKey(u => new { u.LojaId, u.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CaixaDaLoja>().WithMany().HasForeignKey(v => new { v.LojaId, v.CaixaId })
                .HasPrincipalKey(c => new { c.LojaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Cliente>().WithMany().HasForeignKey(v => new { v.LojaId, v.ClienteId })
                .HasPrincipalKey(c => new { c.LojaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(v => v.LojaId == LojaId);
        });

        modelo.Entity<VendaItem>(e =>
        {
            e.ToTable("venda_item", t => t.HasCheckConstraint("venda_item_quantidade_check", "quantidade > 0"));
            e.Property(i => i.Id).UseIdentityAlwaysColumn();
            e.Property(i => i.Preco).HasPrecision(12, 2);
            e.Property(i => i.CustoTotal).HasPrecision(12, 2);
            e.Property(i => i.Total).HasPrecision(12, 2);
            e.HasAlternateKey(i => new { i.LojaId, i.Id });
            e.HasOne<Venda>().WithMany(v => v.Itens).HasForeignKey(i => new { i.LojaId, i.VendaId })
                .HasPrincipalKey(v => new { v.LojaId, v.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Produto>().WithMany().HasForeignKey(i => new { i.LojaId, i.ProdutoId })
                .HasPrincipalKey(p => new { p.LojaId, p.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(i => new { i.LojaId, i.VendaId }).HasDatabaseName("venda_item_venda");
            e.HasQueryFilter(i => i.LojaId == LojaId);
        });

        modelo.Entity<MovimentoDeCaixa>(e =>
        {
            e.ToTable("caixa_mov", t =>
            {
                t.HasCheckConstraint("caixa_mov_meio_check", "meio IN ('dinheiro','pix','cartao')");
                t.HasCheckConstraint("caixa_mov_valor_check", "valor <> 0");
            });
            e.Property(m => m.Id).UseIdentityAlwaysColumn();
            e.Property(m => m.Valor).HasPrecision(12, 2);
            e.Property(m => m.CriadoEm).HasDefaultValueSql("now()");
            e.HasOne<CaixaDaLoja>().WithMany().HasForeignKey(m => new { m.LojaId, m.CaixaId })
                .HasPrincipalKey(c => new { c.LojaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Venda>().WithMany().HasForeignKey(m => new { m.LojaId, m.VendaId })
                .HasPrincipalKey(v => new { v.LojaId, v.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Usuario>().WithMany().HasForeignKey(m => new { m.LojaId, m.UsuarioId })
                .HasPrincipalKey(u => new { u.LojaId, u.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ContaFinanceira>().WithMany().HasForeignKey(m => new { m.LojaId, m.ContaId })
                .HasPrincipalKey(c => new { c.LojaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(m => new { m.LojaId, m.CaixaId }).HasDatabaseName("caixa_mov_caixa");
            e.HasQueryFilter(m => m.LojaId == LojaId);
        });
    }
}
