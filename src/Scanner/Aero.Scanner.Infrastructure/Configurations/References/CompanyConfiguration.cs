using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Audits;
using Aero.Shared.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace Aero.Scanner.Infrastructure.Configurations.References;

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("Companies", "references");
        builder.HasKey(c => c.Code);

        builder.Property(c => c.Code)
        .HasMaxLength(20)
        .HasColumnType("citext")
        .HasColumnName("Code")
        .IsRequired();


        builder.Property(c => c.Name)
            .HasMaxLength(150)
            .HasColumnType("citext")
            .IsRequired();


        builder.Property(c => c.Email).HasMaxLength(150);
        builder.Property(c => c.Phone).HasMaxLength(30);
        builder.Property(c => c.Address).HasMaxLength(300);

        builder.Property(c => c.Type)
            .IsRequired();

        builder.Property(h => h.CreatedAt).IsRequired();
        builder.Property(h => h.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(h => h.UpdatedAt).IsRequired();
        builder.Property(h => h.UpdatedBy).HasMaxLength(100).IsRequired();

        builder.HasAuditType<Company, CompanyLog>();
        builder.HasAuditDisplayName(p => p.Code, "Code");
        builder.HasAuditDisplayName(p => p.Name, "Name");
        builder.HasAuditDisplayName(p => p.Type, "Type");
        builder.HasAuditDisplayName(p => p.Email, "Email");
        builder.HasAuditDisplayName(p => p.Phone, "Phone");
        builder.HasAuditDisplayName(p => p.Address, "Address");
    }
}

