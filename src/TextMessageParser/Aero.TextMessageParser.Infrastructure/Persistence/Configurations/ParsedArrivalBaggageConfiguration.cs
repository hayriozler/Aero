using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Infrastructure.Persistence.Configurations;

internal sealed class ParsedArrivalBaggageConfiguration : IEntityTypeConfiguration<ParsedArrivalBaggage>
{
    public void Configure(EntityTypeBuilder<ParsedArrivalBaggage> builder)
    {
        builder.ToTable("ParsedArrivalBaggages", "ops");
        builder.HasKey(e => e.Id).HasName("PK_ParsedArrivalBaggageId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.TagNumber).HasMaxLength(10).IsRequired();
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.OriginAirport).HasMaxLength(3);
        builder.Property(e => e.ArrivalAirport).HasMaxLength(3);
        builder.Property(e => e.WeightIndicator).HasMaxLength(10);
        builder.Property(e => e.CheckedBagCount).HasMaxLength(10);
        builder.Property(e => e.CheckedWeight).HasMaxLength(10);
        builder.Property(e => e.UncheckedWeight).HasMaxLength(10);
        builder.Property(e => e.WeightUnit).HasMaxLength(10);
        builder.Property(e => e.Status).HasMaxLength(10).IsRequired();
        builder.Property(e => e.StatusChangedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.ProcessingData).HasColumnType("jsonb");
        builder.Property(e => e.LastTextMessageId).HasColumnType("BIGINT");
        builder.Property(e => e.LastMessageAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.CreatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.UpdatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();

        // The final guard: one row per inbound bag on a flight, whatever the processing order or concurrency.
        // FlightDay tells the years apart. The text is in the key for the rows without a full date, which NULLS NOT DISTINCT keeps unique.
        builder.HasIndex(e => new { e.TagNumber, e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasDatabaseName("UX_ParsedArrivalBaggages_Tag_Flight");
        builder.HasIndex(e => new { e.AirlineCode, e.FlightNumber, e.FlightDate });
        builder.HasIndex(e => e.PassengerId);

        builder.HasOne(e => e.Passenger).WithMany().HasForeignKey(e => e.PassengerId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class ArrivalBaggageEventConfiguration : IEntityTypeConfiguration<ArrivalBaggageEvent>
{
    public void Configure(EntityTypeBuilder<ArrivalBaggageEvent> builder)
    {
        builder.ToTable("ArrivalBaggageEvents", "ops");
        builder.HasKey(e => e.Id).HasName("PK_ArrivalBaggageEventId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.ParsedArrivalBaggageId).HasColumnType("BIGINT");
        builder.Property(e => e.TagNumber).HasMaxLength(10).IsRequired();
        builder.Property(e => e.MessageType).HasMaxLength(10).IsRequired();
        builder.Property(e => e.TextMessageId).HasColumnType("BIGINT");
        builder.Property(e => e.EventTimeUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.SourceAirport).HasMaxLength(3).IsRequired();
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Origin).HasMaxLength(3);
        builder.Property(e => e.Data).HasColumnType("jsonb").IsRequired();
        builder.Property(e => e.CreatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.ConsumedAt).HasColumnType("TIMESTAMPTZ");

        // The feed (GET /api/arrivalbaggageevents): events nobody has acknowledged yet.
        builder.HasIndex(e => e.Id).HasDatabaseName("IX_ArrivalBaggageEvents_Unconsumed")
            .HasFilter("\"IsConsumed\" = false AND (\"Applied\" = true OR \"MessageType\" = '" + Consts.BPM + "')");
        builder.HasIndex(e => e.ParsedArrivalBaggageId);
        builder.HasIndex(e => e.TagNumber);
        // A text message is processed once: one event per bag and flight.
        builder.HasIndex(e => new { e.TextMessageId, e.TagNumber, e.AirlineCode, e.FlightNumber, e.FlightDate }).IsUnique()
            .HasDatabaseName("UX_ArrivalBaggageEvents_Message_Tag");

        builder.HasOne(e => e.Baggage).WithMany().HasForeignKey(e => e.ParsedArrivalBaggageId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<TextMessage>().WithMany().HasForeignKey(e => e.TextMessageId).OnDelete(DeleteBehavior.Cascade);
    }
}
