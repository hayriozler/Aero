using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Infrastructure.Persistence.Configurations;

internal sealed class ParsedDepartureBaggageConfiguration : IEntityTypeConfiguration<ParsedDepartureBaggage>
{
    public void Configure(EntityTypeBuilder<ParsedDepartureBaggage> builder)
    {
        builder.ToTable("ParsedDepartureBaggages", "ops");
        builder.HasKey(e => e.Id).HasName("PK_ParsedDepartureBaggageId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.TagNumber).HasMaxLength(10).IsRequired();
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Destination).HasMaxLength(3);
        builder.Property(e => e.SourceAirport).HasMaxLength(3);
        builder.Property(e => e.WeightIndicator).HasMaxLength(10);
        builder.Property(e => e.CheckedBagCount).HasMaxLength(10);
        builder.Property(e => e.CheckedWeight).HasMaxLength(10);
        builder.Property(e => e.UncheckedWeight).HasMaxLength(10);
        builder.Property(e => e.WeightUnit).HasMaxLength(10);
        builder.Property(e => e.BagLength).HasMaxLength(10);
        builder.Property(e => e.BagWidth).HasMaxLength(10);
        builder.Property(e => e.BagHeight).HasMaxLength(10);
        builder.Property(e => e.BaggageTypeCode).HasMaxLength(10);
        builder.Property(e => e.Status).HasMaxLength(10).IsRequired();
        builder.Property(e => e.StatusChangedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.ProcessingData).HasColumnType("jsonb");
        builder.Property(e => e.LastTextMessageId).HasColumnType("BIGINT");
        builder.Property(e => e.LastMessageAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.CreatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.UpdatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();

        // The final guard: one row per bag on a flight, whatever the processing order or concurrency.
        // FlightDay tells the years apart. The text is in the key for the rows without a full date, which NULLS NOT DISTINCT keeps unique.
        builder.HasIndex(e => new { e.TagNumber, e.AirlineCode, e.FlightNumber, e.FlightDay, e.FlightDate })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasDatabaseName("UX_ParsedDepartureBaggages_Tag_Flight");
        builder.HasIndex(e => new { e.AirlineCode, e.FlightNumber, e.FlightDate });
        builder.HasIndex(e => e.PassengerId);

        builder.HasOne(e => e.Passenger).WithMany().HasForeignKey(e => e.PassengerId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(e => e.Onwards).WithOne().HasForeignKey(e => e.ParsedDepartureBaggageId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ParsedDepartureBaggageOnwardConfiguration : IEntityTypeConfiguration<ParsedDepartureBaggageOnward>
{
    public void Configure(EntityTypeBuilder<ParsedDepartureBaggageOnward> builder)
    {
        builder.ToTable("ParsedDepartureBaggageOnwards", "ops");
        builder.HasKey(e => e.Id).HasName("PK_ParsedDepartureBaggageOnwardId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.ParsedDepartureBaggageId).HasColumnType("BIGINT");
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Destination).HasMaxLength(3).IsRequired();
        builder.HasIndex(e => e.ParsedDepartureBaggageId);
    }
}

internal sealed class ParsedPassengerConfiguration : IEntityTypeConfiguration<ParsedPassenger>
{
    public void Configure(EntityTypeBuilder<ParsedPassenger> builder)
    {
        builder.ToTable("ParsedPassengers", "ops");
        builder.HasKey(e => e.Id).HasName("PK_ParsedPassengerId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.PassengerKey).HasMaxLength(200).IsRequired();
        builder.Property(e => e.PnrAddress).HasMaxLength(20);
        builder.Property(e => e.Name).HasMaxLength(100).IsRequired();
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.SequenceNumber).HasMaxLength(10);
        builder.Property(e => e.SecurityNumber).HasMaxLength(10);
        builder.Property(e => e.SeatNumber).HasMaxLength(5);
        builder.Property(e => e.CreatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.UpdatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.HasIndex(e => e.PassengerKey).IsUnique().HasDatabaseName("UX_ParsedPassengers_Key");
        builder.HasIndex(e => e.PnrAddress);
    }
}

internal sealed class DepartureBaggageEventConfiguration : IEntityTypeConfiguration<DepartureBaggageEvent>
{
    public void Configure(EntityTypeBuilder<DepartureBaggageEvent> builder)
    {
        builder.ToTable("DepartureBaggageEvents", "ops");
        builder.HasKey(e => e.Id).HasName("PK_DepartureBaggageEventId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.ParsedDepartureBaggageId).HasColumnType("BIGINT");
        builder.Property(e => e.TagNumber).HasMaxLength(10);
        builder.Property(e => e.MessageType).HasMaxLength(10).IsRequired();
        builder.Property(e => e.TextMessageId).HasColumnType("BIGINT");
        builder.Property(e => e.EventTimeUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.SourceAirport).HasMaxLength(3).IsRequired();
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Destination).HasMaxLength(3);
        builder.Property(e => e.Data).HasColumnType("jsonb").IsRequired();
        builder.Property(e => e.CreatedAtUtc).HasColumnType("TIMESTAMPTZ").IsRequired();
        builder.Property(e => e.ConsumedAt).HasColumnType("TIMESTAMPTZ");

        // The feed (GET /api/parsedmessages): events nobody has acknowledged yet.
        builder.HasIndex(e => e.Id).HasDatabaseName("IX_DepartureBaggageEvents_Unconsumed")
            .HasFilter("\"IsConsumed\" = false AND (\"Applied\" = true OR \"MessageType\" = '" + Consts.BPM + "')");
        builder.HasIndex(e => e.ParsedDepartureBaggageId);
        builder.HasIndex(e => e.TagNumber);
        // A text message is processed once: one event per bag and flight (a BPM can name a bag on two). (A NULL tag, a BCM, is never equal to another NULL.)
        builder.HasIndex(e => new { e.TextMessageId, e.TagNumber, e.AirlineCode, e.FlightNumber, e.FlightDate }).IsUnique()
            .HasDatabaseName("UX_DepartureBaggageEvents_Message_Tag");

        builder.HasOne(e => e.Baggage).WithMany().HasForeignKey(e => e.ParsedDepartureBaggageId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<TextMessage>().WithMany().HasForeignKey(e => e.TextMessageId).OnDelete(DeleteBehavior.Cascade);
    }
}
