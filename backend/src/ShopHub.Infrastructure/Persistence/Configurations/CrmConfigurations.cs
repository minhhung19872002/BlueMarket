using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopHub.Domain.Crm;
using ShopHub.Domain.Iam;

namespace ShopHub.Infrastructure.Persistence.Configurations;

// UC60–UC62: khách hàng trong CRM — schema "crm"

internal sealed class CustomerStatusConfiguration : IEntityTypeConfiguration<CustomerStatus>
{
    public void Configure(EntityTypeBuilder<CustomerStatus> b)
    {
        b.ToTable("customer_statuses", "crm");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Color).HasMaxLength(20).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500);
        b.HasIndex(x => x.Code).IsUnique().HasFilter("deleted_at IS NULL").HasDatabaseName("ux_customer_statuses_code");
    }
}

internal sealed class CustomerTierConfiguration : IEntityTypeConfiguration<CustomerTier>
{
    public void Configure(EntityTypeBuilder<CustomerTier> b)
    {
        b.ToTable("customer_tiers", "crm", t =>
        {
            t.HasCheckConstraint("ck_customer_tiers_min_spend", "min_spend >= 0");
            t.HasCheckConstraint("ck_customer_tiers_min_orders", "min_orders >= 0");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Benefits).HasMaxLength(2000);
        b.Property(x => x.IconUrl).HasMaxLength(500);
        b.Property(x => x.Color).HasMaxLength(20).IsRequired();
        b.HasIndex(x => x.Code).IsUnique().HasFilter("deleted_at IS NULL").HasDatabaseName("ux_customer_tiers_code");
    }
}

internal sealed class CustomerProfileConfiguration : IEntityTypeConfiguration<CustomerProfile>
{
    public void Configure(EntityTypeBuilder<CustomerProfile> b)
    {
        b.ToTable("customer_profiles", "crm");
        b.HasKey(x => x.Id);
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Note).HasMaxLength(CustomerProfile.NoteMax);
        b.Property(x => x.Tags).HasColumnType("text[]");
        b.HasIndex(x => x.UserId).IsUnique().HasDatabaseName("ux_customer_profiles_user");
        b.HasIndex(x => x.StatusId).HasDatabaseName("ix_customer_profiles_status");
        b.HasIndex(x => x.TierId).HasDatabaseName("ix_customer_profiles_tier");
        b.HasIndex(x => x.TotalSpend).HasDatabaseName("ix_customer_profiles_spend");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerStatus>().WithMany().HasForeignKey(x => x.StatusId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerTier>().WithMany().HasForeignKey(x => x.TierId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MarketingCampaignConfiguration : IEntityTypeConfiguration<MarketingCampaign>
{
    public void Configure(EntityTypeBuilder<MarketingCampaign> b)
    {
        b.ToTable("campaigns", "crm", t => t.HasCheckConstraint("ck_crm_campaigns_period", "end_at > start_at"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Goal).HasMaxLength(1000);
        b.Property(x => x.AudienceProvinceCode).HasMaxLength(10);
        b.Property(x => x.Channels).HasConversion<int>();
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Message).HasMaxLength(1000).IsRequired();
        b.Property(x => x.Link).HasMaxLength(500);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
        b.Property(x => x.Version).IsRowVersion();
        b.HasIndex(x => new { x.Status, x.ScheduledAt }).HasDatabaseName("ix_crm_campaigns_status");
    }
}

internal sealed class CampaignRecipientConfiguration : IEntityTypeConfiguration<CampaignRecipient>
{
    public void Configure(EntityTypeBuilder<CampaignRecipient> b)
    {
        b.ToTable("campaign_recipients", "crm");
        b.HasKey(x => x.Id);
        b.HasOne<MarketingCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CampaignId, x.UserId }).IsUnique().HasDatabaseName("ux_crm_campaign_recipients");
        b.HasIndex(x => x.UserId).HasDatabaseName("ix_crm_campaign_recipients_user");
    }
}
