using Microsoft.EntityFrameworkCore;

namespace VehicleWeightMeasurementSystem.Web.Data;

/// <summary>
/// Minimal, read-only EF Core context for the three monitoring tables:
/// dbo.Vehicles, dbo.Axles and dbo.Lines. It is deliberately separate from the
/// WinForms context so the web application cannot accidentally modify records.
/// </summary>
public sealed class MonitoringDbContext : DbContext
{
    public MonitoringDbContext(DbContextOptions<MonitoringDbContext> options)
        : base(options)
    {
    }

    public DbSet<VehicleRecord> Vehicles => Set<VehicleRecord>();

    public DbSet<AxleRecord> Axles => Set<AxleRecord>();

    public DbSet<LineRecord> Lines => Set<LineRecord>();

    public DbSet<CameraPhotoRecord> CameraPhotos => Set<CameraPhotoRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<VehicleRecord>(entity =>
        {
            entity.ToTable("Vehicles", "dbo");
            entity.HasKey(v => v.Id);
            entity.Property(v => v.Id).ValueGeneratedNever();
            entity.Property(v => v.PlateNumber).HasMaxLength(50);
            entity.Property(v => v.CrimeCodes).HasMaxLength(200);
            entity.Property(v => v.MaxAllowedWeightForClass).IsRequired();
            entity.Property(v => v.MaxAllowedSpeedForClass).IsRequired();
            entity.Property(v => v.TotalOverWeight).IsRequired();
            entity.HasIndex(v => v.Timestamp);
            entity.HasIndex(v => v.LineId);
        });

        modelBuilder.Entity<AxleRecord>(entity =>
        {
            entity.ToTable("Axles", "dbo");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Id).ValueGeneratedNever();
            entity.Property(a => a.Weight).IsRequired();
            entity.HasIndex(a => a.VehicleId);
        });

        modelBuilder.Entity<LineRecord>(entity =>
        {
            entity.ToTable("Lines", "dbo");
            entity.HasKey(l => l.Id);
            entity.Property(l => l.Id).ValueGeneratedNever();
            entity.Property(l => l.LineCode).HasMaxLength(50).IsRequired();
            entity.Property(l => l.LineName).HasMaxLength(100).IsRequired();
            entity.Property(l => l.IsActive).IsRequired();
        });

        modelBuilder.Entity<CameraPhotoRecord>(entity =>
        {
            entity.ToTable("CameraPhotos", "dbo");
            entity.HasKey(photo => photo.Id);
            entity.Property(photo => photo.Id).ValueGeneratedNever();
            entity.Property(photo => photo.FullPath).HasMaxLength(1000);
            entity.Property(photo => photo.CapturedAt);
            entity.Property(photo => photo.ImportedAt);
            entity.HasIndex(photo => photo.VehicleId);
        });
    }
}
