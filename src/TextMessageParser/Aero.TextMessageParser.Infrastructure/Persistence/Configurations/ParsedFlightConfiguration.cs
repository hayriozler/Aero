using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Infrastructure.Persistence.Configurations;

internal sealed class ParsedFlightConfiguration : IEntityTypeConfiguration<ParsedFlight>
{
    public void Configure(EntityTypeBuilder<ParsedFlight> builder)
    {
        builder.ToTable("ParsedFlights", "messages");
        builder.HasKey(e => e.Id).HasName("PK_ParsedFlightId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Airport).HasMaxLength(3).IsRequired();
        builder.Property(e => e.State).HasMaxLength(10).IsRequired();
        builder.Property(e => e.StateChangedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.OpenedAtUtc).HasColumnType("TIMESTAMPTZ");
        builder.Property(e => e.ClosedAtUtc).HasColumnType("TIMESTAMPTZ");
        builder.Property(e => e.LastTextMessageId).HasColumnType("BIGINT");
        builder.Property(e => e.LastMessageAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.CreatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.UpdatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();

        // The final guard: one row per flight at an airport, whatever the processing order or concurrency.
        builder.HasIndex(e => new { e.AirlineCode, e.FlightNumber, e.FlightDate, e.Airport })
            .IsUnique()
            .HasDatabaseName("UX_ParsedFlights_Flight");
    }
}

internal sealed class FlightEventConfiguration : IEntityTypeConfiguration<FlightEvent>
{
    public void Configure(EntityTypeBuilder<FlightEvent> builder)
    {
        builder.ToTable("FlightEvents", "messages");
        builder.HasKey(e => e.Id).HasName("PK_FlightEventId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.ParsedFlightId).HasColumnType("BIGINT");
        builder.Property(e => e.MessageType).HasMaxLength(10).IsRequired();
        builder.Property(e => e.TextMessageId).HasColumnType("BIGINT");
        builder.Property(e => e.EventTimeUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Airport).HasMaxLength(3).IsRequired();
        builder.Property(e => e.CreatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.ConsumedAt).HasColumnType("TIMESTAMPTZ");

        // The feed (GET /api/flightevents): events nobody has acknowledged yet.
        builder.HasIndex(e => e.Id).HasDatabaseName("IX_FlightEvents_Unconsumed").HasFilter("\"IsConsumed\" = false AND \"Applied\" = true");
        builder.HasIndex(e => e.ParsedFlightId);
        // A text message is processed once: one event per message.
        builder.HasIndex(e => e.TextMessageId).IsUnique().HasDatabaseName("UX_FlightEvents_Message");

        builder.HasOne(e => e.Flight).WithMany().HasForeignKey(e => e.ParsedFlightId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<TextMessage>().WithMany().HasForeignKey(e => e.TextMessageId).OnDelete(DeleteBehavior.Cascade);
    }
}
