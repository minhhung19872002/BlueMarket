using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopHub.Domain.Catalog;
using ShopHub.Domain.Engage;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Shops;

namespace ShopHub.Infrastructure.Persistence.Configurations;

internal sealed class WishlistConfiguration : IEntityTypeConfiguration<Wishlist>
{
    public void Configure(EntityTypeBuilder<Wishlist> b)
    {
        b.ToTable("wishlists", "engage");
        b.HasKey(w => w.Id);
        b.HasOne<User>().WithMany().HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Product>().WithMany().HasForeignKey(w => w.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(w => new { w.UserId, w.ProductId }).IsUnique().HasDatabaseName("ux_wishlists_user_product");
        b.HasIndex(w => w.ProductId).HasDatabaseName("ix_wishlists_product");
    }
}

internal sealed class ShopLegalDocumentConfiguration : IEntityTypeConfiguration<ShopLegalDocument>
{
    public void Configure(EntityTypeBuilder<ShopLegalDocument> b)
    {
        b.ToTable("shop_legal_documents", "shop");
        b.HasKey(d => d.Id);
        b.Property(d => d.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(d => d.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(d => d.Title).HasMaxLength(200).IsRequired();
        b.Property(d => d.ObjectKey).HasMaxLength(300).IsRequired();
        b.Property(d => d.Number).HasMaxLength(50);
        b.Property(d => d.RejectReason).HasMaxLength(500);
        b.HasIndex(d => new { d.ShopId, d.Status }).HasDatabaseName("ix_shop_legal_documents_shop");
        b.HasOne<Shop>().WithMany().HasForeignKey(d => d.ShopId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ShopLinkGroupConfiguration : IEntityTypeConfiguration<ShopLinkGroup>
{
    public void Configure(EntityTypeBuilder<ShopLinkGroup> b)
    {
        b.ToTable("shop_link_groups", "shop");
        b.HasKey(g => g.Id);
        b.Property(g => g.Name).HasMaxLength(100).IsRequired();
    }
}

internal sealed class ShopLinkMemberConfiguration : IEntityTypeConfiguration<ShopLinkMember>
{
    public void Configure(EntityTypeBuilder<ShopLinkMember> b)
    {
        b.ToTable("shop_link_members", "shop");
        b.HasKey(m => new { m.GroupId, m.ShopId });
        // A shop sits in one group at most
        b.HasIndex(m => m.ShopId).IsUnique().HasDatabaseName("ux_shop_link_members_shop");
        b.HasOne<ShopLinkGroup>().WithMany().HasForeignKey(m => m.GroupId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Shop>().WithMany().HasForeignKey(m => m.ShopId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ShopFollowerConfiguration : IEntityTypeConfiguration<ShopFollower>
{
    public void Configure(EntityTypeBuilder<ShopFollower> b)
    {
        b.ToTable("shop_followers", "shop");
        b.HasKey(f => f.Id);
        b.HasOne<Shop>().WithMany().HasForeignKey(f => f.ShopId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(f => new { f.ShopId, f.UserId }).IsUnique().HasDatabaseName("ux_shop_followers_shop_user");
        b.HasIndex(f => f.UserId).HasDatabaseName("ix_shop_followers_user");
    }
}

internal sealed class CartAddConfiguration : IEntityTypeConfiguration<CartAdd>
{
    public void Configure(EntityTypeBuilder<CartAdd> b)
    {
        b.ToTable("cart_adds", "engage", t => t.HasCheckConstraint("ck_cart_adds_quantity", "quantity > 0"));
        b.HasKey(a => a.Id);
        b.Property(a => a.SessionKey).HasMaxLength(64);
        b.HasOne<Product>().WithMany().HasForeignKey(a => a.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(a => a.AddedAt).HasDatabaseName("ix_cart_adds_at");
        b.HasIndex(a => new { a.ProductId, a.AddedAt }).HasDatabaseName("ix_cart_adds_product");
    }
}

internal sealed class ProductReportConfiguration : IEntityTypeConfiguration<ProductReport>
{
    public void Configure(EntityTypeBuilder<ProductReport> b)
    {
        b.ToTable("product_reports", "catalog");
        b.HasKey(r => r.Id);
        b.Property(r => r.Reason).HasConversion<string>().HasMaxLength(30);
        b.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(r => r.Details).HasMaxLength(1000);
        b.Property(r => r.Resolution).HasMaxLength(500);
        b.HasOne<Product>().WithMany().HasForeignKey(r => r.ProductId).OnDelete(DeleteBehavior.Cascade);
        // One open report per reporter and product
        b.HasIndex(r => new { r.ProductId, r.ReporterId }).IsUnique().HasFilter("status = 'Open'").HasDatabaseName("ux_product_reports_open");
        b.HasIndex(r => new { r.Status, r.CreatedAt }).HasDatabaseName("ix_product_reports_status");
    }
}

internal sealed class ProductViewConfiguration : IEntityTypeConfiguration<ProductView>
{
    public void Configure(EntityTypeBuilder<ProductView> b)
    {
        b.ToTable("product_views", "engage");
        b.HasKey(v => v.Id);
        b.Property(v => v.SessionKey).HasMaxLength(64);
        b.Property(v => v.Source).HasConversion<string>().HasMaxLength(20).HasDefaultValue(ViewSource.Direct);
        b.HasOne<Product>().WithMany().HasForeignKey(v => v.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(v => new { v.UserId, v.ViewedAt }).HasDatabaseName("ix_product_views_user");
        b.HasIndex(v => new { v.SessionKey, v.ViewedAt }).HasDatabaseName("ix_product_views_session");
        b.HasIndex(v => new { v.ProductId, v.ViewedAt }).HasDatabaseName("ix_product_views_product");
    }
}

internal sealed class SearchLogConfiguration : IEntityTypeConfiguration<SearchLog>
{
    public void Configure(EntityTypeBuilder<SearchLog> b)
    {
        b.ToTable("search_logs", "engage");
        b.HasKey(l => l.Id);
        b.Property(l => l.Keyword).HasMaxLength(100).IsRequired();
        b.Property(l => l.DisplayKeyword).HasMaxLength(100);
        b.HasIndex(l => new { l.OccurredAt, l.Keyword }).HasDatabaseName("ix_search_logs_time");
        b.HasIndex(l => l.Keyword).HasDatabaseName("ix_search_logs_keyword").HasOperators("text_pattern_ops");
    }
}

internal sealed class PostConfiguration : IEntityTypeConfiguration<Domain.Content.Post>
{
    public void Configure(EntityTypeBuilder<Domain.Content.Post> b)
    {
        b.ToTable("posts", "content");
        b.HasKey(p => p.Id);
        b.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.Slug).HasMaxLength(120).IsRequired();
        b.Property(p => p.Title).HasMaxLength(Domain.Content.Post.TitleMax).IsRequired();
        b.Property(p => p.Summary).HasMaxLength(Domain.Content.Post.SummaryMax);
        b.Property(p => p.CoverUrl).HasMaxLength(1000);
        b.Property(p => p.AuthorName).HasMaxLength(150);
        b.Property(p => p.Category).HasMaxLength(100);
        b.Property(p => p.MetaTitle).HasMaxLength(200);
        b.Property(p => p.MetaDescription).HasMaxLength(500);
        b.Property(p => p.Tags).HasColumnType("text[]");
        b.Property(p => p.ProductIds).HasColumnType("uuid[]");
        b.HasOne<Shop>().WithMany().HasForeignKey(p => p.ShopId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(p => p.Slug).IsUnique().HasFilter("deleted_at IS NULL").HasDatabaseName("ux_posts_slug");
        b.HasIndex(p => new { p.Kind, p.Status, p.PublishAt });
        b.HasIndex(p => p.ShopId);
    }
}

internal sealed class PostCommentConfiguration : IEntityTypeConfiguration<Domain.Content.PostComment>
{
    public void Configure(EntityTypeBuilder<Domain.Content.PostComment> b)
    {
        b.ToTable("post_comments", "content");
        b.HasKey(c => c.Id);
        b.Property(c => c.Body).HasMaxLength(Domain.Content.PostComment.BodyMax).IsRequired();
        b.HasOne<Domain.Content.Post>().WithMany().HasForeignKey(c => c.PostId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(c => new { c.PostId, c.CreatedAt });
    }
}

internal sealed class SupportConversationConfiguration : IEntityTypeConfiguration<SupportConversation>
{
    public void Configure(EntityTypeBuilder<SupportConversation> b)
    {
        b.ToTable("support_conversations", "engage");
        b.HasKey(c => c.Id);
        b.Property(c => c.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(c => c.LastMessagePreview).HasMaxLength(SupportConversation.PreviewMax);
        b.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(c => c.UserId).IsUnique().HasDatabaseName("ux_support_conversations_user");
        b.HasIndex(c => new { c.Status, c.LastMessageAt });
    }
}

internal sealed class SupportMessageConfiguration : IEntityTypeConfiguration<SupportMessage>
{
    public void Configure(EntityTypeBuilder<SupportMessage> b)
    {
        b.ToTable("support_messages", "engage");
        b.HasKey(m => m.Id);
        b.Property(m => m.Body).HasMaxLength(SupportMessage.BodyMax).IsRequired();
        b.HasOne<SupportConversation>().WithMany().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(m => new { m.ConversationId, m.CreatedAt });
    }
}
