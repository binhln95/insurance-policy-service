using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PolicyService.Infrastructure.Persistence.Inbox;
using PolicyService.Infrastructure.Persistence.Outbox;

namespace PolicyService.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Type).HasMaxLength(200);
        builder.Property(m => m.Payload).HasColumnType("jsonb");
        builder.Property(m => m.LastError).HasMaxLength(2000);
        // The publisher polls unprocessed messages oldest first.
        builder.HasIndex(m => new { m.OccurredAt, m.Id }).HasFilter("processed_at IS NULL").HasDatabaseName("ix_outbox_messages_unprocessed");
    }
}

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_messages");
        builder.HasKey(m => m.Id).HasName("pk_inbox_messages");
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Type).HasMaxLength(200);
        builder.Property(m => m.Source).HasMaxLength(100);
        builder.Property(m => m.Outcome).HasMaxLength(20);
        builder.Property(m => m.Error).HasMaxLength(2000);
    }
}
