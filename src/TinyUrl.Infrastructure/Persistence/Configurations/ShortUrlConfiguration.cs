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

        // Base62'de en az 4 karakterlik temiz kısa kodlar ("4c92" ve sonrası) üretmek için
        // PostgreSQL sequence başlangıç değerini 1.000.000 olarak ayarlıyoruz.
        builder.Property(x => x.Id)
            .HasColumnName("id")
            .UseIdentityByDefaultColumn()
            .HasIdentityOptions(startValue: 1_000_000);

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

        // Okuma yönlendirmesi Id üzerinden yapılsa da veri bütünlüğü ve yönetim sorguları için
        // short_code kolonunda benzersiz indeks (Unique Index) tutuyoruz.
        builder.HasIndex(x => x.ShortCode)
            .IsUnique()
            .HasDatabaseName("ix_short_urls_short_code");
    }
}