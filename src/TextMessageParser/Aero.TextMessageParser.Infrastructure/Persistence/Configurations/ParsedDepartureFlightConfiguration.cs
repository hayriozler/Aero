using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Infrastructure.Persistence.Configurations;

internal sealed class ParsedDepartureFlightConfiguration : IEntityTypeConfiguration<ParsedDepartureFlight>
{
    public void Configure(EntityTypeBuilder<ParsedDepartureFlight> builder)
    {
        builder.ToTable("ParsedDepartureFlights", "ops");
        builder.HasKey(e => e.Id).HasName("PK_ParsedDepartureFlightId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Airport).HasMaxLength(3).IsRequired();
        builder.Property(e => e.NextDestination).HasMaxLength(3);
        builder.Property(e => e.FinalDestination).HasMaxLength(3);
        builder.Property(e => e.State).HasMaxLength(10).IsRequired();
        builder.Property(e => e.StateChangedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.OpenedAtUtc).HasColumnType("TIMESTAMPTZ");
        builder.Property(e => e.ClosedAtUtc).HasColumnType("TIMESTAMPTZ");
        builder.Property(e => e.LastTextMessageId).HasColumnType("BIGINT");
        builder.Property(e => e.LastMessageAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.CreatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.UpdatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();

        // The final guard: one row per flight at an airport, whatever the processing order or concurrency.
        // FlightDay tells the years apart. The text is in the key for the rows without a full date, which NULLS NOT DISTINCT keeps unique.
        builder.HasIndex(e => new { e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate, e.Airport })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasDatabaseName("UX_ParsedDepartureFlights_Flight");

        // The destinations are a collection (a flight can have several), never part of the key.
        builder.HasMany(e => e.Destinations).WithOne().HasForeignKey(d => d.ParsedDepartureFlightId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Destinations).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ParsedDepartureFlightDestinationConfiguration : IEntityTypeConfiguration<ParsedDepartureFlightDestination>
{
    public void Configure(EntityTypeBuilder<ParsedDepartureFlightDestination> builder)
    {
        builder.ToTable("ParsedDepartureFlightDestinations", "ops");
        builder.HasKey(e => e.Id).HasName("PK_ParsedDepartureFlightDestinationId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.ParsedDepartureFlightId).HasColumnType("BIGINT");
        builder.Property(e => e.Airport).HasMaxLength(3).IsRequired();
        builder.Property(e => e.TextMessageId).HasColumnType("BIGINT");
        builder.Property(e => e.CreatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();

        // One row per destination of a flight: the guard that makes a repeated message idempotent.
        builder.HasIndex(e => new { e.ParsedDepartureFlightId, e.Airport }).IsUnique().HasDatabaseName("UX_ParsedDepartureFlightDestinations_Flight_Airport");
    }
}

internal sealed class DepartureFlightEventConfiguration : IEntityTypeConfiguration<DepartureFlightEvent>
{
    public void Configure(EntityTypeBuilder<DepartureFlightEvent> builder)
    {
        builder.ToTable("DepartureFlightEvents", "ops");
        builder.HasKey(e => e.Id).HasName("PK_DepartureFlightEventId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.ParsedDepartureFlightId).HasColumnType("BIGINT");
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

        // The feed (GET /api/flightevents): events nobody has acknowledged yet.
        builder.HasIndex(e => e.Id).HasDatabaseName("IX_DepartureFlightEvents_Unconsumed").HasFilter("\"IsConsumed\" = false AND \"Applied\" = true");
        builder.HasIndex(e => e.ParsedDepartureFlightId);
        // A text message is processed once: one event per message.
        builder.HasIndex(e => e.TextMessageId).IsUnique().HasDatabaseName("UX_DepartureFlightEvents_Message");

        builder.HasOne(e => e.Flight).WithMany().HasForeignKey(e => e.ParsedDepartureFlightId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<TextMessage>().WithMany().HasForeignKey(e => e.TextMessageId).OnDelete(DeleteBehavior.Cascade);
    }
}
