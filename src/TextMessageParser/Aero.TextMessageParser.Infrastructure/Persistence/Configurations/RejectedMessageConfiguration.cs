using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Infrastructure.Persistence.Configurations;

internal sealed class RejectedMessageConfiguration : IEntityTypeConfiguration<RejectedMessage>
{
    public void Configure(EntityTypeBuilder<RejectedMessage> builder)
    {
        builder.ToTable("RejectedMessage", "ops");

        builder.HasKey(e => e.Id).HasName("PK_RejectedMessageId");

        builder.Property(e => e.Id)
            .HasColumnType("BIGINT")
            .HasColumnOrder(0);

        builder.Property(e => e.RawMessage)
            .HasColumnType("TEXT")
            .HasMaxLength(RejectedMessage.MaxRawLength)
            .IsRequired(false)
            .HasColumnOrder(1);

        builder.Property(e => e.Title)
            .HasColumnType("VARCHAR")
            .HasMaxLength(200)
            .IsRequired()
            .HasColumnOrder(2);

        builder.Property(e => e.Detail)
            .HasColumnType("VARCHAR")
            .HasMaxLength(500)
            .IsRequired()
            .HasColumnOrder(3);

        builder.Property(e => e.ClientIp)
            .HasColumnType("VARCHAR")
            .HasMaxLength(45)
            .IsRequired(false)
            .HasColumnOrder(4);

        builder.Property(e => e.ClientId)
            .HasColumnType("VARCHAR")
            .HasMaxLength(100)
            .IsRequired(false)
            .HasColumnOrder(5);

        builder.Property(e => e.TenantId)
            .HasColumnType("VARCHAR")
            .HasMaxLength(100)
            .IsRequired(false)
            .HasColumnOrder(6);

        builder.Property(e => e.CreatedAtUtc)
            .HasColumnType("TIMESTAMPTZ")
            .IsRequired()
            .HasColumnOrder(7);

        builder.HasIndex(e => e.CreatedAtUtc).HasDatabaseName("IX_RejectedMessage_CreatedAtUtc");
    }
}
