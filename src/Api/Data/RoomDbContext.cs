using Microsoft.EntityFrameworkCore;

namespace SmartRoomControl.Api.Data;

public sealed class RoomDbContext(DbContextOptions<RoomDbContext> options) : DbContext(options)
{
    public DbSet<RoomEntity> Rooms => Set<RoomEntity>();
    public DbSet<DeviceEntity> Devices => Set<DeviceEntity>();
    public DbSet<ScenarioEntity> Scenarios => Set<ScenarioEntity>();
    public DbSet<MacroStepEntity> MacroSteps => Set<MacroStepEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RoomEntity>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Name).IsRequired().HasMaxLength(120);
            entity.HasMany(r => r.Devices)
                .WithOne(d => d.Room)
                .HasForeignKey(d => d.RoomId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(r => r.Scenarios)
                .WithOne(s => s.Room)
                .HasForeignKey(s => s.RoomId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DeviceEntity>(entity =>
        {
            entity.HasKey(d => d.Id);
            entity.HasIndex(d => new { d.RoomId, d.Code }).IsUnique();
            entity.Property(d => d.Code).IsRequired().HasMaxLength(40);
            entity.Property(d => d.DisplayName).IsRequired().HasMaxLength(120);
            entity.Property(d => d.Host).IsRequired().HasMaxLength(120);
        });

        modelBuilder.Entity<ScenarioEntity>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Name).IsRequired().HasMaxLength(120);
            entity.HasMany(s => s.Steps)
                .WithOne(st => st.Scenario)
                .HasForeignKey(st => st.ScenarioId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MacroStepEntity>(entity =>
        {
            entity.HasKey(st => st.Id);
            entity.Property(st => st.DeviceCode).IsRequired().HasMaxLength(40);
            entity.Property(st => st.Command).IsRequired().HasMaxLength(200);
        });
    }
}
