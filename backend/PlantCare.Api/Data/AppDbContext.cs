using Microsoft.EntityFrameworkCore;
using PlantCare.Api.Models;

namespace PlantCare.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Plant> Plants => Set<Plant>();

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<PlantProfile> PlantProfiles => Set<PlantProfile>();

    public DbSet<CareTask> CareTasks => Set<CareTask>();

    public DbSet<CareTaskLog> CareTaskLogs => Set<CareTaskLog>();

    public DbSet<PlantNote> PlantNotes => Set<PlantNote>();

    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();

    public DbSet<JobRunLog> JobRuns => Set<JobRunLog>();

    public DbSet<NotificationDigest> NotificationDigests => Set<NotificationDigest>();

    public DbSet<PlantProfileTranslation> PlantProfileTranslations => Set<PlantProfileTranslation>();

    public DbSet<PlantHealthCheck> PlantHealthChecks => Set<PlantHealthCheck>();

    public DbSet<Device> Devices => Set<Device>();

    public DbSet<DeviceWateringLog> DeviceWateringLogs => Set<DeviceWateringLog>();

    public DbSet<VacationSettings> VacationSettings => Set<VacationSettings>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlantProfile>(entity =>
        {
            entity.Property(p => p.LightRequirement).HasConversion<string>();
            entity.HasIndex(p => p.CommonName).IsUnique();
        });

        modelBuilder.Entity<PlantProfileTranslation>(entity =>
        {
            entity.HasOne(t => t.PlantProfile)
                .WithMany(p => p.Translations)
                .HasForeignKey(t => t.PlantProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(t => new { t.PlantProfileId, t.Language }).IsUnique();
        });

        modelBuilder.Entity<Room>(entity =>
        {
            entity.Property(r => r.Orientation).HasConversion<string>();
            entity.Property(r => r.LightExposure).HasConversion<string>();
            entity.Property(r => r.Humidity).HasConversion<string>();
            entity.HasIndex(r => r.Name).IsUnique();
        });

        modelBuilder.Entity<Plant>(entity =>
        {
            entity.Property(p => p.SoilType).HasConversion<string>();
            entity.Property(p => p.HealthStatus).HasConversion<string>();
            entity.Property(p => p.SoilWetSource).HasConversion<string>();

            entity.HasOne(p => p.PlantProfile)
                .WithMany(pp => pp.Plants)
                .HasForeignKey(p => p.PlantProfileId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(p => p.Room)
                .WithMany(r => r.Plants)
                .HasForeignKey(p => p.RoomId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(p => p.Device)
                .WithMany(d => d.Plants)
                .HasForeignKey(p => p.DeviceId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Device>(entity =>
        {
            entity.Property(d => d.Type).HasConversion<string>();
            entity.Property(d => d.CommandStyle).HasConversion<string>();
            entity.Property(d => d.WaterLevel).HasConversion<string>();
        });

        modelBuilder.Entity<DeviceWateringLog>(entity =>
        {
            entity.HasOne<Plant>()
                .WithMany()
                .HasForeignKey(l => l.PlantId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(l => new { l.PlantId, l.SentAt });
        });

        modelBuilder.Entity<PlantHealthCheck>(entity =>
        {
            entity.Property(h => h.Status).HasConversion<string>();

            entity.HasOne(h => h.Plant)
                .WithMany(p => p.HealthChecks)
                .HasForeignKey(h => h.PlantId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(h => new { h.PlantId, h.CheckedAt });
        });

        modelBuilder.Entity<CareTask>(entity =>
        {
            entity.Property(t => t.Type).HasConversion<string>();

            entity.HasOne(t => t.Plant)
                .WithMany(p => p.CareTasks)
                .HasForeignKey(t => t.PlantId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(t => new { t.PlantId, t.Type }).IsUnique();
        });

        modelBuilder.Entity<JobRunLog>(entity =>
        {
            entity.HasIndex(j => j.RanAt);
        });

        modelBuilder.Entity<JournalEntry>(entity =>
        {
            entity.HasOne(j => j.Plant)
                .WithMany()
                .HasForeignKey(j => j.PlantId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(j => new { j.PlantId, j.EntryDate });
        });

        modelBuilder.Entity<PlantNote>(entity =>
        {
            entity.HasOne(n => n.Plant)
                .WithMany()
                .HasForeignKey(n => n.PlantId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(n => new { n.PlantId, n.CreatedAt });
        });

        modelBuilder.Entity<CareTaskLog>(entity =>
        {
            entity.HasOne(l => l.CareTask)
                .WithMany(t => t.Logs)
                .HasForeignKey(l => l.CareTaskId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.Property(l => l.Method).HasConversion<string>();

            entity.HasIndex(l => new { l.CareTaskId, l.DoneAt });
        });

        modelBuilder.Entity<NotificationDigest>(entity =>
        {
            entity.HasIndex(d => d.SentAt);
        });

        modelBuilder.Entity<VacationSettings>(entity =>
        {
            // Singleton row keyed by VacationSettings.SingletonId; the id is written
            // explicitly (ValueGeneratedNever) so it stays provider-portable.
            entity.HasKey(v => v.Id);
            entity.Property(v => v.Id).ValueGeneratedNever();
        });
    }
}
