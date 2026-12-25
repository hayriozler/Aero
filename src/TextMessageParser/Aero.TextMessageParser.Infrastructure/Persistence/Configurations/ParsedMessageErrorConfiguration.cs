using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.TextMessageParser.Infrastructure.Persistence.Configurations;

internal sealed class ParsedMessageErrorConfiguration : IEntityTypeConfiguration<ParsedMessageError>
{
    public void Configure(EntityTypeBuilder<ParsedMessageError> builder)
    {
        var table = builder.ToTable("ParsedMessageError", "ops");

        builder.HasKey(e => e.Id).HasName("PK_ParsedMessageErrorId");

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
      .HasColumnOrder(3)
      .IsRequired(false);

        builder.Property(e => e.CreatedAtUtc)
       .HasColumnType("TIMESTAMPTZ")
       .IsRequired()
       .HasColumnOrder(4);

        builder.HasIndex(e => e.MessageId);
        builder.HasOne<TextMessage>().WithMany().HasForeignKey(e => e.MessageId).OnDelete(DeleteBehavior.Cascade);
    }
}
