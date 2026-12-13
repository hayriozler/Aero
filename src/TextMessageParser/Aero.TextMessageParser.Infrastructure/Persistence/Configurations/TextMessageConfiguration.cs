using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Infrastructure.Persistence.Configurations;

internal sealed class TextMessageConfiguration : IEntityTypeConfiguration<TextMessage>
{
    public void Configure(EntityTypeBuilder<TextMessage> builder)
    {
        var table = builder.ToTable("TextMessages", "ops");

        builder.HasKey(e => e.Id).HasName("PK_TextMessageId");

        builder.Property(e => e.Id)
        .HasColumnType("BIGINT")
        .HasColumnOrder(0);

        builder.OwnsOne(e => e.Header, header =>
        {
            header.Property(e => e.Identifier)
            .HasColumnType("VARCHAR")
            .HasMaxLength(3)
            .HasColumnOrder(2);

            header.Property(e => e.SecondaryIdentifier)
           .HasColumnType("VARCHAR")
           .HasMaxLength(3)
           .HasColumnOrder(3);

            header.Property(e => e.ChangeOfStatus)
           .HasColumnType("VARCHAR")
           .HasMaxLength(3)
           .HasColumnOrder(4);

            header.HasIndex(x => new { x.Identifier, x.SecondaryIdentifier, x.ChangeOfStatus });

        });
        builder.OwnsOne(e => e.Footer, footer =>
        {
            footer.Property(e => e.EndIdentifier)
            .HasColumnType("VARCHAR")
            .HasMaxLength(6)
            .HasColumnOrder(5);
        });
        builder.Property(e => e.Message)
       .HasColumnType("TEXT")
       .HasMaxLength(4000)
       .HasColumnOrder(6);


        builder.Property(e => e.Status)
        .HasConversion(v => TextMessageStatusStore.ToStored(v), s => TextMessageStatusStore.FromStored(s))
        .HasColumnType("TEXT")
        .HasMaxLength(10)
        .HasColumnOrder(7);

        builder.Property(e => e.ProcessingStartedAt)
            .HasColumnType("TIMESTAMPTZ")
            .HasColumnOrder(8);


        builder.Property(e => e.AttemptCount)
            .HasColumnType("INTEGER")
            .HasDefaultValue(0)
            .HasColumnOrder(11);

        builder.Property(e => e.SenderKey).HasMaxLength(100).IsRequired();
        builder.Property(e => e.MessageType).HasMaxLength(10).IsRequired();
        // 64 hex characters; a legacy copy that was folded into its first occurrence carries a "#<id>" suffix.
        builder.Property(e => e.TextHash).HasMaxLength(80).IsRequired();
        builder.Property(e => e.DuplicateCount).HasDefaultValue(0);
        builder.Property(e => e.DedupSequence).HasDefaultValue(0);
        builder.Property(e => e.ProcessingStatus).HasMaxLength(10).IsRequired().HasDefaultValue(TextMessageProcessingStatus.Received);
        builder.Property(e => e.ConsumedAt).HasColumnType("TIMESTAMPTZ");
        builder.Property(e => e.LastReceivedAt).HasColumnType("TIMESTAMPTZ").IsRequired();

        // The final guard of the duplicate check: two copies arriving together take the same sequence, only one is stored.
        builder.HasIndex(e => new { e.SenderKey, e.MessageType, e.TextHash, e.DedupSequence })
            .IsUnique()
            .HasDatabaseName("UX_TextMessages_Dedup");

        builder.Ignore(e => e.Completed);

        builder.Property(e => e.ProcessedAtUtc)
           .HasColumnType("TIMESTAMPTZ")
           .IsRequired(false)
           .HasColumnOrder(9);

        builder.Property(e => e.ReceivedAtUtc)
          .HasColumnType("TIMESTAMPTZ")
          .IsRequired()
          .HasColumnOrder(10);

        builder.HasIndex(x => x.ReceivedAtUtc)
            .HasDatabaseName("IX_TextMessages_Pending")
            .HasFilter("\"Status\" = '" + TextMessageStatusStore.NotProcessed + "'");

        builder.HasIndex(x => x.ProcessingStartedAt)
            .HasDatabaseName("IX_TextMessages_Processing")
            .HasFilter("\"Status\" = '" + TextMessageStatusStore.Processing + "'");

    }
}
