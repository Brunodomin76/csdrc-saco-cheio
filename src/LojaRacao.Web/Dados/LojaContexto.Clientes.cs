using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Dados;

public partial class LojaContexto
{
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Pet> Pets => Set<Pet>();
    public DbSet<Entrega> Entregas => Set<Entrega>();
    public DbSet<ContaFinanceira> Contas => Set<ContaFinanceira>();

    private void ConfigurarClientes(ModelBuilder modelo)
    {
        modelo.Entity<Cliente>(e =>
        {
            e.ToTable("cliente", t => t.HasCheckConstraint("cliente_limite_check", "limite >= 0"));
            e.Property(c => c.Id).UseIdentityAlwaysColumn();
            e.Property(c => c.Limite).HasPrecision(12, 2).HasDefaultValue(0m);
            e.Property(c => c.Ativo).HasDefaultValue(true);
            e.HasAlternateKey(c => new { c.LojaId, c.Id });
            e.HasOne<Loja>().WithMany().HasForeignKey(c => c.LojaId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(c => c.LojaId == LojaId);
        });

        modelo.Entity<Pet>(e =>
        {
            e.ToTable("pet", t => t.HasCheckConstraint("pet_consumo_g_dia_check", "consumo_g_dia > 0"));
            e.Property(p => p.Id).UseIdentityAlwaysColumn();
            e.HasOne<Cliente>().WithMany(c => c.Pets).HasForeignKey(p => new { p.LojaId, p.ClienteId })
                .HasPrincipalKey(c => new { c.LojaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Produto>().WithMany().HasForeignKey(p => new { p.LojaId, p.ProdutoId })
                .HasPrincipalKey(p => new { p.LojaId, p.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(p => p.LojaId == LojaId);
        });

        modelo.Entity<Entrega>(e =>
        {
            e.ToTable("entrega", t => t.HasCheckConstraint(
                "entrega_status_check", "status IN ('separar','em_rota','entregue','cancelada')"));
            e.Property(x => x.Id).UseIdentityAlwaysColumn();
            e.HasOne<Venda>().WithMany().HasForeignKey(x => new { x.LojaId, x.VendaId })
                .HasPrincipalKey(v => new { v.LojaId, v.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.LojaId, x.VendaId }).IsUnique();
            e.HasQueryFilter(x => x.LojaId == LojaId);
        });

        modelo.Entity<ContaFinanceira>(e =>
        {
            e.ToTable("conta", t =>
            {
                t.HasCheckConstraint("conta_tipo_check", "tipo IN ('pagar','receber')");
                t.HasCheckConstraint("conta_valor_check", "valor > 0");
            });
            e.Property(c => c.Id).UseIdentityAlwaysColumn();
            e.Property(c => c.Valor).HasPrecision(12, 2);
            e.HasAlternateKey(c => new { c.LojaId, c.Id });
            e.HasOne<Loja>().WithMany().HasForeignKey(c => c.LojaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Cliente>().WithMany().HasForeignKey(c => new { c.LojaId, c.ClienteId })
                .HasPrincipalKey(c => new { c.LojaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Venda>().WithMany().HasForeignKey(c => new { c.LojaId, c.VendaId })
                .HasPrincipalKey(v => new { v.LojaId, v.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(c => new { c.LojaId, c.Tipo, c.Vencimento }).HasDatabaseName("conta_aberta")
                .HasFilter("quitada_em IS NULL AND cancelada_em IS NULL");
            e.HasQueryFilter(c => c.LojaId == LojaId);
        });
    }
}
