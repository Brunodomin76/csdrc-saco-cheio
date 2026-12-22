using System.Text.RegularExpressions;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Dados;

public partial class LojaContexto(DbContextOptions<LojaContexto> opcoes, LojaAtual lojaAtual)
    : IdentityDbContext<Usuario, IdentityRole<long>, long>(opcoes)
{
    public DbSet<Loja> Lojas => Set<Loja>();
    public DbSet<RegistroAuditoria> Auditoria => Set<RegistroAuditoria>();

    // Lida a cada consulta pelos filtros abaixo. Sem loja definida, os filtros não devolvem nada.
    private long? LojaId => lojaAtual.Id;

    protected override void OnModelCreating(ModelBuilder modelo)
    {
        base.OnModelCreating(modelo);

        modelo.Entity<Loja>(e =>
        {
            e.ToTable("loja", t =>
            {
                t.HasCheckConstraint("loja_desconto_max_pct_check", "desconto_max_pct BETWEEN 0 AND 100");
                t.HasCheckConstraint("loja_prazo_fiado_dias_check", "prazo_fiado_dias > 0");
            });
            e.Property(l => l.Id).UseIdentityAlwaysColumn();
            e.Property(l => l.Fuso).HasDefaultValue(Loja.FusoPadrao);
            // Sem o sentinela, o EF trocaria um desconto de 0% pelo padrão do banco.
            e.Property(l => l.DescontoMaxPct).HasPrecision(5, 2)
                .HasDefaultValue(Loja.DescontoPadrao).HasSentinel(Loja.DescontoPadrao);
            e.Property(l => l.PrazoFiadoDias)
                .HasDefaultValue(Loja.PrazoFiadoPadrao).HasSentinel(Loja.PrazoFiadoPadrao);
            e.HasQueryFilter(l => l.Id == LojaId);
        });

        modelo.Entity<Usuario>(e =>
        {
            e.ToTable("usuario");
            e.Property(u => u.Id).UseIdentityAlwaysColumn();
            e.Property(u => u.Ativo).HasDefaultValue(true);
            e.HasAlternateKey(u => new { u.LojaId, u.Id });
            e.HasOne<Loja>().WithMany().HasForeignKey(u => u.LojaId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(u => u.LojaId == LojaId);
        });

        modelo.Entity<RegistroAuditoria>(e =>
        {
            e.ToTable("auditoria");
            e.Property(a => a.Id).UseIdentityAlwaysColumn();
            e.Property(a => a.CriadoEm).HasDefaultValueSql("now()");
            e.Property(a => a.Antes).HasColumnType("jsonb");
            e.Property(a => a.Depois).HasColumnType("jsonb");
            e.HasOne<Loja>().WithMany().HasForeignKey(a => a.LojaId).OnDelete(DeleteBehavior.Restrict);
            // A loja faz parte da chave: o banco recusa ligar o registro a alguém de outra loja.
            e.HasOne<Usuario>().WithMany()
                .HasForeignKey(a => new { a.LojaId, a.UsuarioId })
                .HasPrincipalKey(u => new { u.LojaId, u.Id })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(a => new { a.LojaId, a.CriadoEm }).IsDescending(false, true).HasDatabaseName("auditoria_data");
            e.HasQueryFilter(a => a.LojaId == LojaId);
        });

        ConfigurarEstoque(modelo);
        ConfigurarVendas(modelo);
        ConfigurarClientes(modelo);

        modelo.Entity<IdentityRole<long>>().HasData(
            Cargo(1, Cargos.Gerencia, "5b0c4b1e-9d3f-4b56-8a55-0a7c1f6f3a01"),
            Cargo(2, Cargos.Balcao, "5b0c4b1e-9d3f-4b56-8a55-0a7c1f6f3a02"),
            Cargo(3, Cargos.Entregador, "5b0c4b1e-9d3f-4b56-8a55-0a7c1f6f3a03"));

        UsarNomesDoEsquema(modelo);
    }

    private static IdentityRole<long> Cargo(long id, string nome, string versao) =>
        new(nome) { Id = id, NormalizedName = nome.ToUpperInvariant(), ConcurrencyStamp = versao };

    /// <summary>Colunas em minúsculas com sublinhado nas tabelas do sistema. As demais do Identity ficam no padrão dele.</summary>
    private static void UsarNomesDoEsquema(ModelBuilder modelo)
    {
        foreach (var entidade in modelo.Model.GetEntityTypes())
        {
            if (entidade.GetTableName() is not { } tabela || tabela.StartsWith("AspNet", StringComparison.Ordinal)) continue;
            foreach (var coluna in entidade.GetProperties())
                coluna.SetColumnName(InicioDePalavra().Replace(coluna.Name, "_$0").ToLowerInvariant());
        }
    }

    [GeneratedRegex("(?<!^)[A-Z]")]
    private static partial Regex InicioDePalavra();

    public override int SaveChanges(bool aceitar)
    {
        ConferirLoja();
        return base.SaveChanges(aceitar);
    }

    public override Task<int> SaveChangesAsync(bool aceitar, CancellationToken cancelar = default)
    {
        ConferirLoja();
        return base.SaveChangesAsync(aceitar, cancelar);
    }

    private void ConferirLoja()
    {
        foreach (var item in ChangeTracker.Entries<IDaLoja>())
        {
            if (item.State is EntityState.Unchanged or EntityState.Detached) continue;

            if (item.Entity is RegistroAuditoria && item.State != EntityState.Added)
                throw new InvalidOperationException("A auditoria só aceita registros novos.");

            if (item.State == EntityState.Added && item.Entity.LojaId == 0)
                item.Entity.LojaId = LojaId ?? throw new InvalidOperationException("Gravação sem loja definida.");

            // No login ainda não há loja atual; fora dele, ninguém grava em outra loja.
            if (LojaId is { } atual && item.Entity.LojaId != atual)
                throw new InvalidOperationException("Gravação em registro de outra loja.");

            if (item.State == EntityState.Modified && item.Property(nameof(IDaLoja.LojaId)).IsModified)
            {
                if (!Equals(item.Property(nameof(IDaLoja.LojaId)).OriginalValue, item.Entity.LojaId))
                    throw new InvalidOperationException("Um registro não muda de loja.");
            }
        }
    }
}
