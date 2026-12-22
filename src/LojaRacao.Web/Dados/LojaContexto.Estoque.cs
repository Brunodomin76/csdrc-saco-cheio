using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Dados;

public partial class LojaContexto
{
    public DbSet<Produto> Produtos => Set<Produto>();
    public DbSet<Lote> Lotes => Set<Lote>();
    public DbSet<MovimentoDeEstoque> MovimentosDeEstoque => Set<MovimentoDeEstoque>();

    private void ConfigurarEstoque(ModelBuilder modelo)
    {
        modelo.Entity<Produto>(e =>
        {
            e.ToTable("produto", t =>
            {
                t.HasCheckConstraint("produto_unidade_check", "unidade IN ('un','kg')");
                t.HasCheckConstraint("produto_preco_check", "preco > 0");
                t.HasCheckConstraint("produto_minimo_check", "minimo >= 0");
                t.HasCheckConstraint("produto_peso_g_check", "peso_g > 0");
            });
            e.Property(p => p.Id).UseIdentityAlwaysColumn();
            e.Property(p => p.Preco).HasPrecision(12, 2);
            e.Property(p => p.Minimo).HasDefaultValue(0);
            e.Property(p => p.Ativo).HasDefaultValue(true);
            e.HasAlternateKey(p => new { p.LojaId, p.Id });
            e.HasOne<Loja>().WithMany().HasForeignKey(p => p.LojaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Produto>().WithMany()
                .HasForeignKey(p => new { p.LojaId, p.GranelId })
                .HasPrincipalKey(p => new { p.LojaId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(p => p.LojaId == LojaId);
        });

        modelo.Entity<Lote>(e =>
        {
            e.ToTable("lote", t =>
            {
                t.HasCheckConstraint("lote_custo_check", "custo >= 0");
                t.HasCheckConstraint("lote_saldo_check", "saldo >= 0");
            });
            e.Property(l => l.Id).UseIdentityAlwaysColumn();
            e.Property(l => l.Custo).HasPrecision(12, 2);
            e.Property(l => l.CriadoEm).HasDefaultValueSql("now()");
            e.HasAlternateKey(l => new { l.LojaId, l.Id });
            e.HasOne<Produto>().WithMany()
                .HasForeignKey(l => new { l.LojaId, l.ProdutoId })
                .HasPrincipalKey(p => new { p.LojaId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(l => new { l.LojaId, l.ProdutoId, l.Validade, l.Id })
                .HasFilter("saldo > 0").HasDatabaseName("lote_validade");
            e.HasQueryFilter(l => l.LojaId == LojaId);
        });

        modelo.Entity<MovimentoDeEstoque>(e =>
        {
            e.ToTable("estoque_mov", t =>
            {
                t.HasCheckConstraint("estoque_mov_tipo_check", "tipo IN ('entrada','venda','baixa','abertura','estorno')");
                t.HasCheckConstraint("estoque_mov_quantidade_check", "quantidade <> 0");
            });
            e.Property(m => m.Id).UseIdentityAlwaysColumn();
            e.Property(m => m.CriadoEm).HasDefaultValueSql("now()");
            e.HasOne<Lote>().WithMany()
                .HasForeignKey(m => new { m.LojaId, m.LoteId })
                .HasPrincipalKey(l => new { l.LojaId, l.Id })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Usuario>().WithMany()
                .HasForeignKey(m => new { m.LojaId, m.UsuarioId })
                .HasPrincipalKey(u => new { u.LojaId, u.Id })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(m => m.VendaItem).WithMany()
                .HasForeignKey(m => new { m.LojaId, m.VendaItemId })
                .HasPrincipalKey(i => new { i.LojaId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(m => new { m.LojaId, m.LoteId }).HasDatabaseName("estoque_mov_lote");
            e.HasQueryFilter(m => m.LojaId == LojaId);
        });
    }
}
