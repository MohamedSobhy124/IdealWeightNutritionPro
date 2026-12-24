using IdealWeightNutrition.Domain.Checkout;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IdealWeightNutrition.Infrastructure.Persistence.Configurations;

/// <summary>Matches backend/sql/2026-12-order-refunds.sql.</summary>
internal sealed class OrderRefundConfiguration : IEntityTypeConfiguration<OrderRefund>
{
    public void Configure(EntityTypeBuilder<OrderRefund> builder)
    {
        builder.ToTable("OrderRefunds");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Amount).HasColumnType("decimal(18,2)");
        builder.Property(r => r.Status).HasMaxLength(20).IsRequired();
        builder.Property(r => r.GatewayRefundId).HasMaxLength(200);
        builder.Property(r => r.Reason).HasMaxLength(500);
        builder.Property(r => r.Note).HasMaxLength(500);
        builder.Property(r => r.RequestKey).HasMaxLength(64);
        builder.Property(r => r.CreatedByUserId).HasMaxLength(450);
        builder.Property(r => r.CreatedByEmail).HasMaxLength(256);
        builder.HasOne<OrderHeader>()
            .WithMany()
            .HasForeignKey(r => r.OrderHeaderId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(r => r.OrderHeaderId, "IX_OrderRefunds_OrderHeaderId");
        builder.HasIndex(r => r.OrderHeaderId, "IX_OrderRefunds_Open")
            .IsUnique()
            .HasFilter("[Status] IN (N'Processing', N'NeedsCheck')");
        builder.HasIndex(r => new { r.OrderHeaderId, r.RequestKey }, "IX_OrderRefunds_RequestKey")
            .IsUnique()
            .HasFilter("[RequestKey] IS NOT NULL AND [Status] <> N'Failed'");
    }
}
