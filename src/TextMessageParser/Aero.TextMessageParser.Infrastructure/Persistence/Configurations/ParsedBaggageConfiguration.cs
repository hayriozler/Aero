using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Infrastructure.Persistence.Configurations;

internal sealed class ParsedBaggageConfiguration : IEntityTypeConfiguration<ParsedBaggage>
{
    public void Configure(EntityTypeBuilder<ParsedBaggage> builder)
    {
        builder.ToTable("ParsedBaggages", "messages");
        builder.HasKey(e => e.Id).HasName("PK_ParsedBaggageId");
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
        builder.HasIndex(e => new { e.TagNumber, e.AirlineCode, e.FlightNumber, e.FlightDate })
            .IsUnique()
            .HasDatabaseName("UX_ParsedBaggages_Tag_Flight");
        builder.HasIndex(e => new { e.AirlineCode, e.FlightNumber, e.FlightDate });
        builder.HasIndex(e => e.PassengerId);

        builder.HasOne(e => e.Passenger).WithMany().HasForeignKey(e => e.PassengerId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(e => e.Onwards).WithOne().HasForeignKey(e => e.ParsedBaggageId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ParsedBaggageOnwardConfiguration : IEntityTypeConfiguration<ParsedBaggageOnward>
{
    public void Configure(EntityTypeBuilder<ParsedBaggageOnward> builder)
    {
        builder.ToTable("ParsedBaggageOnwards", "messages");
        builder.HasKey(e => e.Id).HasName("PK_ParsedBaggageOnwardId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.ParsedBaggageId).HasColumnType("BIGINT");
        builder.Property(e => e.AirlineCode).HasMaxLength(3).IsRequired();
        builder.Property(e => e.FlightNumber).HasMaxLength(6).IsRequired();
        builder.Property(e => e.FlightDate).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Destination).HasMaxLength(3).IsRequired();
        builder.HasIndex(e => e.ParsedBaggageId);
    }
}

internal sealed class ParsedPassengerConfiguration : IEntityTypeConfiguration<ParsedPassenger>
{
    public void Configure(EntityTypeBuilder<ParsedPassenger> builder)
    {
        builder.ToTable("ParsedPassengers", "messages");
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

internal sealed class BaggageEventConfiguration : IEntityTypeConfiguration<BaggageEvent>
{
    public void Configure(EntityTypeBuilder<BaggageEvent> builder)
    {
        builder.ToTable("BaggageEvents", "messages");
        builder.HasKey(e => e.Id).HasName("PK_BaggageEventId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
        builder.Property(e => e.ParsedBaggageId).HasColumnType("BIGINT");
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
        builder.HasIndex(e => e.Id).HasDatabaseName("IX_BaggageEvents_Unconsumed").HasFilter("\"IsConsumed\" = false AND \"Applied\" = true");
        builder.HasIndex(e => e.ParsedBaggageId);
        builder.HasIndex(e => e.TagNumber);
        // A text message is processed once: one event per bag. (A NULL tag, a BCM, is never equal to another NULL.)
        builder.HasIndex(e => new { e.TextMessageId, e.TagNumber }).IsUnique().HasDatabaseName("UX_BaggageEvents_Message_Tag");

        builder.HasOne(e => e.Baggage).WithMany().HasForeignKey(e => e.ParsedBaggageId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<TextMessage>().WithMany().HasForeignKey(e => e.TextMessageId).OnDelete(DeleteBehavior.Cascade);
    }
}
