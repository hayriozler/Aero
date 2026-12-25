using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Api.Persistence.Configurations;

internal sealed class ParsedElementErrorConfiguration : IEntityTypeConfiguration<ParsedElementError>
{
    public void Configure(EntityTypeBuilder<ParsedElementError> builder)
    {
        builder.ToTable("ParsedElementError", "ops");

        builder.HasKey(e => e.Id).HasName("PK_ParsedElementErrorId");

        builder.Property(e => e.Id)
            .HasColumnType("BIGINT")
            .HasColumnOrder(0);

        builder.Property(e => e.MessageId)
            .HasColumnType("BIGINT")
            .HasColumnOrder(1);

        builder.Property(e => e.ErrorCode)
            .HasColumnType("VARCHAR")
            .HasMaxLength(50)
            .HasColumnOrder(2);

        builder.Property(e => e.ErrorDescription)
            .HasColumnType("VARCHAR")
            .HasMaxLength(250)
            .IsRequired(false)
            .HasColumnOrder(3);

        builder.Property(e => e.CreatedAtUtc)
            .HasColumnType("TIMESTAMPTZ")
            .IsRequired()
            .HasColumnOrder(4);

        builder.HasIndex(e => e.MessageId);
        builder.HasOne<TextMessage>().WithMany().HasForeignKey(e => e.MessageId).OnDelete(DeleteBehavior.Cascade);

    }
}
