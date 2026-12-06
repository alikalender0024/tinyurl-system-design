using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinyUrl.Domain.Entities;

namespace TinyUrl.Infrastructure.Persistence.Configurations;

public sealed class ShortUrlConfiguration : IEntityTypeConfiguration<ShortUrl>
{
    public void Configure(EntityTypeBuilder<ShortUrl> builder)
    {
        builder.ToTable("short_urls");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .UseIdentityByDefaultColumn()
            .HasIdentityOptions(startValue: 1_000_000);

        builder.Property(x => x.UserId)
            .HasColumnName("user_id");

        builder.Property(x => x.OriginalUrl)
            .HasColumnName("original_url")
            .IsRequired()
            .HasMaxLength(ShortUrl.MaxUrlLength);

        builder.Property(x => x.ShortCode)
            .HasColumnName("short_code")
            .IsRequired()
            .HasMaxLength(16);

        builder.Property(x => x.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .IsRequired();

        // Kullanıcı hesabını silse bile paylaşılan kısa linklerin kırılmaması için SetNull seçildi
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.ShortCode)
            .IsUnique()
            .HasDatabaseName("ix_short_urls_short_code");

        // Kullanıcının linklerini tarih sırasıyla çekerken Index-Only / Sorted Scan sağlar
        builder.HasIndex(x => new { x.UserId, x.CreatedAtUtc })
            .HasDatabaseName("ix_short_urls_user_id_created_at_utc");
    }
}