using Microsoft.EntityFrameworkCore;

namespace PrinzipPriceWatcher.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Subscription>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.HasIndex(s => new { s.ApartmentUrl, s.Email }).IsUnique();
            entity.Property(s => s.ApartmentUrl).HasMaxLength(2048).IsRequired();
            entity.Property(s => s.Email).HasMaxLength(320).IsRequired();
            entity.Property(s => s.LastKnownPrice).HasPrecision(18, 2);
        });
    }
}
