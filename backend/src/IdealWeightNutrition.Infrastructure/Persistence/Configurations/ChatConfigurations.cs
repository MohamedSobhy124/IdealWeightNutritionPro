using IdealWeightNutrition.Domain.Engagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IdealWeightNutrition.Infrastructure.Persistence.Configurations;

/// <summary>Matches backend/sql/2026-12-live-chat.sql.</summary>
internal sealed class ChatConversationConfiguration : IEntityTypeConfiguration<ChatConversation>
{
    public void Configure(EntityTypeBuilder<ChatConversation> builder)
    {
        builder.ToTable("ChatConversations");
        builder.Property(c => c.UserId).HasMaxLength(450);
        builder.Property(c => c.GuestKeyHash).HasMaxLength(64);
        builder.Property(c => c.CustomerName).HasMaxLength(100).IsRequired();
        builder.Property(c => c.Email).HasMaxLength(256);
        builder.Property(c => c.Phone).HasMaxLength(30);
        builder.Property(c => c.AnsweredBy).HasMaxLength(100);
        builder.Property(c => c.Language).HasMaxLength(2).IsRequired();
        builder.Property(c => c.Page).HasMaxLength(300);
        builder.HasIndex(c => c.UserId).IsUnique();
        builder.HasIndex(c => c.GuestKeyHash).IsUnique();
        builder.HasIndex(c => c.LastMessageAt);
        builder.HasMany(c => c.Messages).WithOne().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("ChatMessages");
        builder.Property(m => m.StaffUserId).HasMaxLength(450);
        builder.Property(m => m.StaffName).HasMaxLength(100);
        builder.Property(m => m.Text).HasMaxLength(ChatMessage.MaxLength).IsRequired();
        builder.Property(m => m.ClientId).HasMaxLength(64).IsRequired();
        builder.HasIndex(m => new { m.ConversationId, m.Id });
        builder.HasIndex(m => new { m.ConversationId, m.ClientId }).IsUnique();
    }
}
