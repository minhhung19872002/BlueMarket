using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopHub.Domain.Gift;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Shops;

namespace ShopHub.Infrastructure.Persistence.Configurations;

// SPEC 7.1: phiếu quà tặng Công đoàn — schema "gift"

internal sealed class GiftVoucherBatchConfiguration : IEntityTypeConfiguration<GiftVoucherBatch>
{
    public void Configure(EntityTypeBuilder<GiftVoucherBatch> b)
    {
        b.ToTable("gift_voucher_batches", "gift");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(GiftVoucherBatch.MaxNameLength).IsRequired();
        b.Property(x => x.Description).HasMaxLength(2000);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.RevokeReason).HasMaxLength(500);
        b.HasIndex(x => x.Code).IsUnique().HasDatabaseName("ux_gift_batches_code");
    }
}

internal sealed class GiftVoucherConfiguration : IEntityTypeConfiguration<GiftVoucher>
{
    public void Configure(EntityTypeBuilder<GiftVoucher> b)
    {
        b.ToTable("gift_vouchers", "gift", t => t.HasCheckConstraint("ck_gift_vouchers_balance", "balance >= 0 AND balance <= face_value"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(GiftVoucher.CodeLength).IsRequired();
        b.Property(x => x.Version).IsRowVersion();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.HasOne<GiftVoucherBatch>().WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.Code).IsUnique().HasDatabaseName("ux_gift_vouchers_code");
        // One voucher of a batch per member
        b.HasIndex(x => new { x.BatchId, x.OwnerUserId }).IsUnique().HasDatabaseName("ux_gift_vouchers_owner");
        b.HasIndex(x => new { x.OwnerUserId, x.Status });
    }
}

internal sealed class GiftVoucherTransactionConfiguration : IEntityTypeConfiguration<GiftVoucherTransaction>
{
    public void Configure(EntityTypeBuilder<GiftVoucherTransaction> b)
    {
        b.ToTable("gift_voucher_transactions", "gift", t => t.HasCheckConstraint("ck_gift_tx_amount", "amount > 0"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Note).HasMaxLength(300).IsRequired();
        b.HasOne<GiftVoucher>().WithMany().HasForeignKey(x => x.VoucherId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.VoucherId);
        b.HasIndex(x => x.OrderId);
        b.HasIndex(x => new { x.ShopId, x.CreatedAt });
        b.HasIndex(x => x.CreatedAt);
    }
}

internal sealed class GiftSettlementConfiguration : IEntityTypeConfiguration<GiftSettlement>
{
    public void Configure(EntityTypeBuilder<GiftSettlement> b)
    {
        b.ToTable("gift_settlements", "gift");
        b.HasKey(x => x.Id);
        b.Property(x => x.PaymentReference).HasMaxLength(100);
        b.Ignore(x => x.Net);
        b.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ShopId, x.PeriodFrom, x.PeriodTo }).IsUnique().HasDatabaseName("ux_gift_settlements_period");
    }
}
