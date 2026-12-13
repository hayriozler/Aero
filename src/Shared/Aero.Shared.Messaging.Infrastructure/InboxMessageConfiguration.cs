using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Shared.Messaging.Infrastructure;

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    private const string _openRows = "\"Status\" IN ('Pending', 'Waiting')";

    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("InboxMessages", "messaging");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Source).HasMaxLength(InboxMessage.MaxSourceLength);
        builder.Property(m => m.MessageId);
        builder.Property(m => m.Type).HasMaxLength(InboxMessage.MaxTypeLength);
        builder.Property(m => m.Version);
        builder.Property(m => m.OrderingKey).HasMaxLength(InboxMessage.MaxKeyLength);
        builder.Property(m => m.Payload).HasColumnType("jsonb");
        builder.Property(m => m.OccurredAtUtc);
        builder.Property(m => m.ReceivedAtUtc);
        builder.Property(m => m.Replay);
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(m => m.WaitingFor).HasMaxLength(InboxMessage.MaxKeyLength);
        builder.Property(m => m.BlocksKey);
        builder.Property(m => m.Attempts);
        builder.Property(m => m.NextAttemptAtUtc);
        builder.Property(m => m.ProcessedAtUtc);
        builder.Property(m => m.LastError).HasMaxLength(InboxMessage.MaxErrorLength);

        builder.HasIndex(m => new { m.Source, m.MessageId }).IsUnique();
        // Open rows only, so choosing the next message does not slow down as handled ones pile up: one index to walk
        // them oldest first, one to find an earlier message of the same ordering key.
        builder.HasIndex(m => m.Id, "IX_InboxMessages_Open").HasFilter(_openRows);
        builder.HasIndex(m => new { m.OrderingKey, m.Id }, "IX_InboxMessages_Open_OrderingKey").HasFilter(_openRows);
        builder.HasIndex(m => m.WaitingFor).HasFilter("\"Status\" = 'Waiting'");
    }
}
