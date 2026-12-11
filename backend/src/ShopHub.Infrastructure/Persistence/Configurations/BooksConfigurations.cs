using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopHub.Domain.Books;
using ShopHub.Domain.Catalog;
using ShopHub.Domain.Shops;

namespace ShopHub.Infrastructure.Persistence.Configurations;

// UC20–UC26: the shop's books (stock documents, cash vouchers, debt ledger) — schema "books"

internal sealed class StockDocumentConfiguration : IEntityTypeConfiguration<StockDocument>
{
    public void Configure(EntityTypeBuilder<StockDocument> b)
    {
        b.ToTable("stock_documents", "books");
        b.HasKey(x => x.Id);
        b.Property(x => x.Version).IsRowVersion();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Number).HasMaxLength(40).IsRequired();
        b.Property(x => x.Note).HasMaxLength(500);
        b.Ignore(x => x.Direction);
        b.Ignore(x => x.DebtAmount);
        b.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Cascade);
        // Numbers stay unique even across deleted documents (never reused)
        b.HasIndex(x => new { x.ShopId, x.Number }).IsUnique().HasDatabaseName("ux_stock_documents_number");
        b.HasIndex(x => new { x.ShopId, x.Kind, x.DocumentDate });
        b.HasIndex(x => x.OrderId);
        b.HasIndex(x => x.ReturnRequestId);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.DocumentId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class StockDocumentLineConfiguration : IEntityTypeConfiguration<StockDocumentLine>
{
    public void Configure(EntityTypeBuilder<StockDocumentLine> b)
    {
        b.ToTable("stock_document_lines", "books");
        b.HasKey(x => x.Id);
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.SkuCode).HasMaxLength(50);
        b.Property(x => x.Variant).HasMaxLength(100);
        b.HasOne<Sku>().WithMany().HasForeignKey(x => x.SkuId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.SkuId);
    }
}

internal sealed class CashVoucherConfiguration : IEntityTypeConfiguration<CashVoucher>
{
    public void Configure(EntityTypeBuilder<CashVoucher> b)
    {
        b.ToTable("cash_vouchers", "books");
        b.HasKey(x => x.Id);
        b.Property(x => x.Version).IsRowVersion();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(15);
        b.Property(x => x.Number).HasMaxLength(40).IsRequired();
        b.Property(x => x.PersonName).HasMaxLength(150);
        b.Property(x => x.Reason).HasMaxLength(300).IsRequired();
        b.Property(x => x.SourceRef).HasMaxLength(50);
        b.Property(x => x.AttachmentUrl).HasMaxLength(1000);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.CancelReason).HasMaxLength(CashVoucher.MaxCancelReasonLength);
        b.Ignore(x => x.DebtAmount);
        b.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.ShopId, x.Number }).IsUnique().HasDatabaseName("ux_cash_vouchers_number");
        b.HasIndex(x => new { x.ShopId, x.Kind, x.VoucherDate });
    }
}

internal sealed class DebtEntryConfiguration : IEntityTypeConfiguration<DebtEntry>
{
    public void Configure(EntityTypeBuilder<DebtEntry> b)
    {
        b.ToTable("debt_entries", "books");
        b.HasKey(x => x.Id);
        b.Property(x => x.SourceType).HasMaxLength(30).IsRequired();
        b.Property(x => x.Number).HasMaxLength(40).IsRequired();
        b.Property(x => x.Description).HasMaxLength(400).IsRequired();
        b.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Partner>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ShopId, x.PartnerId, x.EntryDate });
        // One ledger row per approved document
        b.HasIndex(x => new { x.SourceType, x.SourceId }).IsUnique().HasDatabaseName("ux_debt_entries_source");
    }
}
