using AgendaClinic.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AgendaClinic.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of <see cref="Reminder"/>.</summary>
public sealed class ReminderConfiguration : IEntityTypeConfiguration<Reminder>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Reminder> builder)
    {
        builder.Property(r => r.AppointmentStart).HasColumnType("datetime2(0)");
        builder.Property(r => r.ProcessedAt).HasColumnType("datetime2(0)");
        builder.Property(r => r.Channel).HasConversion<string>().HasMaxLength(10);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(10);
        builder.Property(r => r.Recipient).IsRequired().HasMaxLength(254);
        builder.Property(r => r.Body).IsRequired().HasMaxLength(1000);
        builder.Property(r => r.Error).HasMaxLength(500);
        // One reminder per appointment and start: a second instance of the worker cannot send it twice.
        builder.HasIndex(r => new { r.AppointmentId, r.AppointmentStart }).IsUnique();
        builder.HasIndex(r => r.ProcessedAt);
        builder.HasOne(r => r.Appointment).WithMany().HasForeignKey(r => r.AppointmentId).OnDelete(DeleteBehavior.Cascade);
    }
}
