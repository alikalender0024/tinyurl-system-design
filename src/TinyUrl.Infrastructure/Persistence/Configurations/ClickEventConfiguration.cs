using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinyUrl.Domain.Entities;

namespace TinyUrl.Infrastructure.Persistence.Configurations;

public sealed class ClickEventConfiguration : IEntityTypeConfiguration<ClickEvent>
{
    public void Configure(EntityTypeBuilder<ClickEvent> builder)
    {
        builder.ToTable("click_events");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ShortCode)
            .IsRequired()
            .HasMaxLength(ClickEvent.MaxShortCodeLength);

        builder.Property(x => x.ClickedAtUtc)
            .IsRequired();

        builder.Property(x => x.UserAgent)
            .HasMaxLength(ClickEvent.MaxUserAgentLength);

        builder.Property(x => x.IpAddress)
            .HasMaxLength(ClickEvent.MaxIpAddressLength);

        builder.Property(x => x.Referer)
            .HasMaxLength(ClickEvent.MaxRefererLength);

        // Belirli bir kısa kodun zaman aralığına göre analitik sorguları için bileşik indeks
        builder.HasIndex(x => new { x.ShortCode, x.ClickedAtUtc })
            .HasDatabaseName("ix_click_events_short_code_clicked_at_utc");
    }
}