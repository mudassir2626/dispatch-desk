using Dispatch.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Dispatch.Api.Data;

public class DispatchDbContext(DbContextOptions<DispatchDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<Delivery> Deliveries => Set<Delivery>();
    public DbSet<DeliveryHistoryEntry> DeliveryHistory => Set<DeliveryHistoryEntry>();

    // All times are stored in UTC; this makes sure they come back as DateTimeKind.Utc (serialized with "Z").
    private static readonly ValueConverter<DateTime, DateTime> UtcConverter =
        new(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUser>(b =>
        {
            b.ToTable("Users");
            b.HasKey(u => u.Id);
            b.Property(u => u.Name).HasMaxLength(100).IsRequired();
            b.Property(u => u.Role).HasConversion<string>().HasMaxLength(20).IsRequired();
        });

        modelBuilder.Entity<Driver>(b =>
        {
            b.ToTable("Drivers");
            b.HasKey(d => d.Id);
            b.Property(d => d.Name).HasMaxLength(100).IsRequired();
            b.Property(d => d.Phone).HasMaxLength(30);
            b.Property(d => d.Availability).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(d => d.Version).IsConcurrencyToken();
            b.Ignore(d => d.IsAvailable);
        });

        modelBuilder.Entity<Delivery>(b =>
        {
            b.ToTable("Deliveries");
            b.HasKey(d => d.Id);
            b.Property(d => d.Destination).HasMaxLength(Delivery.DestinationMaxLength).IsRequired();
            b.Property(d => d.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(d => d.Version).IsConcurrencyToken();
            b.Ignore(d => d.Reference);

            b.HasOne(d => d.AssignedDriver)
                .WithMany()
                .HasForeignKey(d => d.AssignedDriverId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasMany(d => d.History)
                .WithOne()
                .HasForeignKey(h => h.DeliveryId)
                .OnDelete(DeleteBehavior.Cascade);
            b.Navigation(d => d.History).UsePropertyAccessMode(PropertyAccessMode.Field);

            // The board filters by status and sorts by promised time.
            b.HasIndex(d => new { d.Status, d.PromisedAt });
        });

        modelBuilder.Entity<DeliveryHistoryEntry>(b =>
        {
            b.ToTable("DeliveryHistory");
            b.HasKey(h => h.Id);
            b.Property(h => h.EventType).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(h => h.FromStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(h => h.ToStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(h => h.FromDriverName).HasMaxLength(100);
            b.Property(h => h.ToDriverName).HasMaxLength(100);
            b.Property(h => h.Reason).HasMaxLength(Delivery.ReasonMaxLength);
            b.Property(h => h.PerformedByName).HasMaxLength(100).IsRequired();
            b.Property(h => h.PerformedByRole).HasConversion<string>().HasMaxLength(20).IsRequired();

            b.HasOne<Driver>().WithMany().HasForeignKey(h => h.FromDriverId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<Driver>().WithMany().HasForeignKey(h => h.ToDriverId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<AppUser>().WithMany().HasForeignKey(h => h.PerformedByUserId).OnDelete(DeleteBehavior.NoAction);

            b.HasIndex(h => new { h.DeliveryId, h.OccurredAt });
        });

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime?))
                    property.SetValueConverter(UtcConverter);
            }
        }
    }
}
