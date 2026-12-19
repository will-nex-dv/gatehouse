using Gatehouse.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Gatehouse.Api.Data
{
    public sealed class GatehouseDbContext : DbContext
    {
        private readonly Guid? _currentOrganizationId;

        public GatehouseDbContext(
            DbContextOptions<GatehouseDbContext> options,
            Guid? currentOrganizationId = null)
            : base(options)
        {
            _currentOrganizationId = currentOrganizationId;
        }

        public DbSet<Organization> Organizations => Set<Organization>();
        public DbSet<User> Users => Set<User>();
        public DbSet<Document> Documents => Set<Document>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Organization>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            });

            modelBuilder.Entity<User>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Email).IsRequired().HasMaxLength(320);
                entity.Property(e => e.Role).IsRequired().HasMaxLength(50);
                entity.HasIndex(e => new { e.OrganizationId, e.Email }).IsUnique();
                entity.HasOne(e => e.Organization)
                      .WithMany(o => o.Users)
                      .HasForeignKey(e => e.OrganizationId);
            });

            modelBuilder.Entity<Document>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Title).IsRequired().HasMaxLength(250);
                entity.Property(e => e.Content).IsRequired();
                entity.HasIndex(e => new { e.OrganizationId, e.Status });
                entity.HasOne(e => e.Organization)
                      .WithMany(o => o.Documents)
                      .HasForeignKey(e => e.OrganizationId);

                entity.HasQueryFilter(e =>
                    !_currentOrganizationId.HasValue || e.OrganizationId == _currentOrganizationId.Value);
            });
        }
    }
}
