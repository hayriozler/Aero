using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Infrastructure.Persistence.Configurations;

internal sealed class ArrivalBaggageEventConfiguration : IEntityTypeConfiguration<ArrivalBaggageEvent>
{
    public void Configure(EntityTypeBuilder<ArrivalBaggageEvent> builder)
    {
        builder.ToTable("ArrivalBaggageEvents", "ops");
        builder.HasKey(e => e.Id).HasName("PK_ArrivalBaggageEventId");
        builder.Property(e => e.Id).HasColumnType("BIGINT");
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

        // The outbox: events the broker has not confirmed yet.
        builder.HasIndex(e => e.Id).HasDatabaseName("IX_ArrivalBaggageEvents_Unconsumed")
            .HasFilter("\"IsConsumed\" = false AND (\"Applied\" = true OR \"MessageType\" = '" + Consts.BPM + "')");
        builder.HasIndex(e => e.TagNumber);
        // A text message is processed once: one event per bag and flight.
        builder.HasIndex(e => new { e.TextMessageId, e.TagNumber, e.AirlineCode, e.FlightNumber, e.FlightDate }).IsUnique()
            .HasDatabaseName("UX_ArrivalBaggageEvents_Message_Tag");

        builder.HasOne<TextMessage>().WithMany().HasForeignKey(e => e.TextMessageId).OnDelete(DeleteBehavior.Cascade);
    }
}
