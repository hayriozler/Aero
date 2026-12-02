using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Shared.Infrastructure.Persistence.Configuration;

public static class AuditConfiguration
{
    public static void Apply<TEntity, TKey>(EntityTypeBuilder<TEntity> builder)
        where TEntity : AuditBase<TKey>
        where TKey : notnull
    {
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.CreatedBy).IsRequired().HasMaxLength(100);
        builder.Property(e => e.UpdatedAt);
        builder.Property(e => e.UpdatedBy).HasMaxLength(100);
    }
}
