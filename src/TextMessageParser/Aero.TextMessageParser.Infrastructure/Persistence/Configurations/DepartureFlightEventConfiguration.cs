using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Infrastructure.Persistence.Configurations;

internal sealed class DepartureFlightEventConfiguration : IEntityTypeConfiguration<DepartureFlightEvent>
{
    public void Configure(EntityTypeBuilder<DepartureFlightEvent> builder)
    {
        builder.ToTable("DepartureFlightEvents", "ops");
        builder.HasKey(e => e.Id).HasName("PK_DepartureFlightEventId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.MessageType).HasMaxLength(10).IsRequired();
        builder.Property(e => e.TextMessageId).HasColumnType("BIGINT");
        builder.Property(e => e.EventTimeUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Airport).HasMaxLength(3).IsRequired();
        builder.Property(e => e.Destination).HasMaxLength(3);
        builder.Property(e => e.CreatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.ConsumedAt).HasColumnType("TIMESTAMPTZ");

        // The outbox: events the broker has not confirmed yet.
        builder.HasIndex(e => e.Id).HasDatabaseName("IX_DepartureFlightEvents_Unconsumed").HasFilter("\"IsConsumed\" = false AND \"Applied\" = true");
        // The last FOM or FCM of a flight, whose destinations the next event carries on.
        builder.HasIndex(e => new { e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate, e.Airport, e.Id })
            .HasDatabaseName("IX_DepartureFlightEvents_Flight");
        // A text message is processed once: one event per message.
        builder.HasIndex(e => e.TextMessageId).IsUnique().HasDatabaseName("UX_DepartureFlightEvents_Message");

        builder.HasOne<TextMessage>().WithMany().HasForeignKey(e => e.TextMessageId).OnDelete(DeleteBehavior.Cascade);
    }
}
