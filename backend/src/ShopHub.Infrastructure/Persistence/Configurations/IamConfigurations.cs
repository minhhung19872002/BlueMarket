using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopHub.Domain.Iam;
using ShopHub.Domain.SystemConfig;

namespace ShopHub.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("users", "iam");
        b.HasKey(u => u.Id);
        b.Property(u => u.Phone).HasMaxLength(15);
        b.Property(u => u.Email).HasMaxLength(254);
        b.Property(u => u.Username).HasMaxLength(30);
        // PBKDF2-SHA512 hashes ("pbkdf2-sha512$iterations$salt$hash", ~135 chars) and legacy BCrypt (60)
        b.Property(u => u.PasswordHash).HasMaxLength(200).IsRequired();
        // AES-GCM ciphertext of a 20-byte TOTP secret
        b.Property(u => u.TotpSecret).HasMaxLength(256);
        b.Ignore(u => u.TwoFactorEnabled);
        b.Property(u => u.FullName).HasMaxLength(100).IsRequired();
        b.Property(u => u.AvatarUrl).HasMaxLength(500);
        b.Property(u => u.Gender).HasConversion<string>().HasMaxLength(10);
        b.Property(u => u.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(u => u.LockReason).HasMaxLength(500);
        b.Property(u => u.Version).IsRowVersion();

        // Uniqueness only among live rows (soft-deleted / anonymised accounts free their identifiers)
        b.HasIndex(u => u.Phone).IsUnique().HasFilter("deleted_at IS NULL AND phone IS NOT NULL").HasDatabaseName("ux_users_phone");
        b.HasIndex(u => u.Email).IsUnique().HasFilter("deleted_at IS NULL AND email IS NOT NULL").HasDatabaseName("ux_users_email");
        b.HasIndex(u => u.Username).IsUnique().HasFilter("deleted_at IS NULL AND username IS NOT NULL").HasDatabaseName("ux_users_username");
        b.HasIndex(u => new { u.CreatedAt, u.Id }).HasDatabaseName("ix_users_created");
    }
}

internal sealed class UnionOrganizationConfiguration : IEntityTypeConfiguration<UnionOrganization>
{
    public void Configure(EntityTypeBuilder<UnionOrganization> b)
    {
        b.ToTable("union_organizations", "iam");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(UnionOrganization.MaxCodeLength).IsRequired();
        b.Property(x => x.Name).HasMaxLength(UnionOrganization.MaxNameLength).IsRequired();
        b.Property(x => x.Level).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ProvinceCode).HasMaxLength(10);
        b.HasOne<UnionOrganization>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.Code).IsUnique().HasFilter("deleted_at IS NULL").HasDatabaseName("ux_union_organizations_code");
        b.HasIndex(x => new { x.ParentId, x.SortOrder });
    }
}

internal sealed class MemberProfileConfiguration : IEntityTypeConfiguration<MemberProfile>
{
    public void Configure(EntityTypeBuilder<MemberProfile> b)
    {
        b.ToTable("member_profiles", "iam");
        b.HasKey(x => x.Id);
        b.Property(x => x.MemberCode).HasMaxLength(30);
        b.Property(x => x.ProvinceCode).HasMaxLength(10);
        b.Property(x => x.WardCode).HasMaxLength(10);
        b.Property(x => x.IdCardCipher).HasMaxLength(256);
        b.Property(x => x.IdCardHash).HasMaxLength(64);
        b.Property(x => x.Ethnicity).HasMaxLength(50);
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Verification).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.RejectReason).HasMaxLength(500);
        b.HasOne<User>().WithOne().HasForeignKey<MemberProfile>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<UnionOrganization>().WithMany().HasForeignKey(x => x.UnionOrganizationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.UserId).IsUnique().HasFilter("deleted_at IS NULL").HasDatabaseName("ux_member_profiles_user");
        b.HasIndex(x => x.MemberCode).IsUnique().HasFilter("deleted_at IS NULL AND member_code IS NOT NULL").HasDatabaseName("ux_member_profiles_code");
        b.HasIndex(x => x.IdCardHash).IsUnique().HasFilter("deleted_at IS NULL AND id_card_hash IS NOT NULL").HasDatabaseName("ux_member_profiles_id_card");
        b.HasIndex(x => new { x.UnionOrganizationId, x.Verification });
    }
}

internal sealed class ConsentRecordConfiguration : IEntityTypeConfiguration<ConsentRecord>
{
    public void Configure(EntityTypeBuilder<ConsentRecord> b)
    {
        b.ToTable("consent_records", "iam");
        b.HasKey(x => x.Id);
        b.Property(x => x.Purpose).HasMaxLength(30).IsRequired();
        b.Property(x => x.PolicyVersion).HasMaxLength(20).IsRequired();
        b.Property(x => x.IpAddress).HasMaxLength(45);
        b.Property(x => x.UserAgent).HasMaxLength(500);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.UserId, x.AcceptedAt });
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("refresh_tokens", "iam");
        b.HasKey(t => t.Id);
        b.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
        b.Property(t => t.Device).HasMaxLength(200);
        b.Property(t => t.Ip).HasMaxLength(64);
        b.Property(t => t.RevokeReason).HasMaxLength(30);
        b.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("ux_refresh_tokens_hash");
        b.HasIndex(t => new { t.UserId, t.FamilyId }).HasDatabaseName("ix_refresh_tokens_user_family");
        b.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OtpCodeConfiguration : IEntityTypeConfiguration<OtpCode>
{
    public void Configure(EntityTypeBuilder<OtpCode> b)
    {
        b.ToTable("otp_codes", "iam");
        b.HasKey(o => o.Id);
        b.Property(o => o.Target).HasMaxLength(254).IsRequired();
        b.Property(o => o.Purpose).HasConversion<string>().HasMaxLength(20);
        b.Property(o => o.CodeHash).HasMaxLength(64).IsRequired();
        b.Property(o => o.VerificationTokenHash).HasMaxLength(64);
        b.Property(o => o.Ip).HasMaxLength(64);
        b.HasIndex(o => new { o.Target, o.CreatedAt }).HasDatabaseName("ix_otp_codes_target_created");
        // SPEC 7.2 limits per IP and for the whole system
        b.HasIndex(o => new { o.Ip, o.CreatedAt }).HasDatabaseName("ix_otp_codes_ip_created");
        b.HasIndex(o => o.CreatedAt).HasDatabaseName("ix_otp_codes_created");
        b.ToTable(t => t.HasCheckConstraint("ck_otp_codes_attempts", "attempts >= 0"));
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> b)
    {
        b.ToTable("roles", "iam");
        b.HasKey(r => r.Id);
        b.Property(r => r.Code).HasMaxLength(50).IsRequired();
        b.Property(r => r.Name).HasMaxLength(100).IsRequired();
        b.Property(r => r.Description).HasMaxLength(500);
        b.HasIndex(r => r.Code).IsUnique().HasFilter("deleted_at IS NULL").HasDatabaseName("ux_roles_code");
        b.HasMany(r => r.Permissions).WithOne().HasForeignKey(p => p.RoleId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(r => r.Permissions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> b)
    {
        b.ToTable("role_permissions", "iam");
        b.HasKey(rp => new { rp.RoleId, rp.PermissionCode });
        b.Property(rp => rp.PermissionCode).HasMaxLength(100);
    }
}

internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> b)
    {
        b.ToTable("permissions", "iam");
        b.HasKey(p => p.Code);
        b.Property(p => p.Code).HasMaxLength(100);
        b.Property(p => p.Module).HasMaxLength(50).IsRequired();
        b.Property(p => p.Name).HasMaxLength(200).IsRequired();
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> b)
    {
        b.ToTable("user_roles", "iam");
        b.HasKey(ur => new { ur.UserId, ur.RoleId });
        b.HasOne<User>().WithMany().HasForeignKey(ur => ur.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Role>().WithMany().HasForeignKey(ur => ur.RoleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UserPermissionConfiguration : IEntityTypeConfiguration<UserPermission>
{
    public void Configure(EntityTypeBuilder<UserPermission> b)
    {
        b.ToTable("user_permissions", "iam");
        b.HasKey(up => new { up.UserId, up.PermissionCode });
        b.Property(up => up.PermissionCode).HasMaxLength(100);
        b.HasOne<User>().WithMany().HasForeignKey(up => up.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Permission>().WithMany().HasForeignKey(up => up.PermissionCode).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PasswordHistoryConfiguration : IEntityTypeConfiguration<PasswordHistory>
{
    public void Configure(EntityTypeBuilder<PasswordHistory> b)
    {
        b.ToTable("password_histories", "iam");
        b.HasKey(h => h.Id);
        b.Property(h => h.PasswordHash).HasMaxLength(200).IsRequired();
        b.HasIndex(h => new { h.UserId, h.CreatedAt }).HasDatabaseName("ix_password_histories_user_created");
        b.HasOne<User>().WithMany().HasForeignKey(h => h.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AdminIpRuleConfiguration : IEntityTypeConfiguration<AdminIpRule>
{
    public void Configure(EntityTypeBuilder<AdminIpRule> b)
    {
        b.ToTable("admin_ip_rules", "iam");
        b.HasKey(r => r.Id);
        b.Property(r => r.Cidr).HasMaxLength(50).IsRequired();
        b.Property(r => r.Note).HasMaxLength(200);
        b.HasIndex(r => r.Cidr).IsUnique().HasFilter("deleted_at IS NULL").HasDatabaseName("ux_admin_ip_rules_cidr");
    }
}

internal sealed class BreakGlassGrantConfiguration : IEntityTypeConfiguration<BreakGlassGrant>
{
    public void Configure(EntityTypeBuilder<BreakGlassGrant> b)
    {
        b.ToTable("break_glass_grants", "iam");
        b.HasKey(g => g.Id);
        b.Property(g => g.Reason).HasMaxLength(1000).IsRequired();
        b.Property(g => g.Permissions).HasColumnType("text[]");
        b.Property(g => g.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(g => g.DecisionNote).HasMaxLength(500);
        // Every authenticated request of a TECH_OPS account looks for its active grant
        b.HasIndex(g => new { g.UserId, g.Status, g.ExpiresAt }).HasDatabaseName("ix_break_glass_grants_user_status");
        b.HasIndex(g => new { g.Status, g.ExpiresAt }).HasDatabaseName("ix_break_glass_grants_status_expires");
        b.HasOne<User>().WithMany().HasForeignKey(g => g.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StaffProfileConfiguration : IEntityTypeConfiguration<StaffProfile>
{
    public void Configure(EntityTypeBuilder<StaffProfile> b)
    {
        b.ToTable("staff_profiles", "iam");
        b.HasKey(p => p.Id);
        b.Property(p => p.Department).HasMaxLength(150);
        b.Property(p => p.Position).HasMaxLength(150);
        b.HasIndex(p => p.UserId).IsUnique().HasFilter("deleted_at IS NULL").HasDatabaseName("ux_staff_profiles_user");
        b.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AddressConfiguration : IEntityTypeConfiguration<Address>
{
    public void Configure(EntityTypeBuilder<Address> b)
    {
        b.ToTable("addresses", "iam");
        b.HasKey(a => a.Id);
        b.Property(a => a.ReceiverName).HasMaxLength(100).IsRequired();
        b.Property(a => a.Phone).HasMaxLength(15).IsRequired();
        b.Property(a => a.ProvinceCode).HasMaxLength(10).IsRequired();
        b.Property(a => a.DistrictCode).HasMaxLength(10);
        b.Property(a => a.WardCode).HasMaxLength(10).IsRequired();
        b.Property(a => a.Street).HasMaxLength(255).IsRequired();
        b.Property(a => a.Type).HasConversion<string>().HasMaxLength(10);
        b.HasIndex(a => a.UserId).HasDatabaseName("ix_addresses_user");
        // At most one default address per user, guaranteed by the database
        b.HasIndex(a => a.UserId).IsUnique().HasFilter("is_default AND deleted_at IS NULL").HasDatabaseName("ux_addresses_default");
        b.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AdminDivision>().WithMany().HasForeignKey(a => a.ProvinceCode).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AdminDivision>().WithMany().HasForeignKey(a => a.DistrictCode).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AdminDivision>().WithMany().HasForeignKey(a => a.WardCode).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AdminDivisionConfiguration : IEntityTypeConfiguration<AdminDivision>
{
    public void Configure(EntityTypeBuilder<AdminDivision> b)
    {
        b.ToTable("admin_divisions", "iam");
        b.HasKey(d => d.Code);
        b.Property(d => d.Code).HasMaxLength(10);
        b.Property(d => d.Name).HasMaxLength(100).IsRequired();
        b.Property(d => d.Level).HasConversion<short>();
        b.Property(d => d.ParentCode).HasMaxLength(10);
        b.Property(d => d.IsActive).HasDefaultValue(true);
        b.HasIndex(d => d.ParentCode).HasDatabaseName("ix_admin_divisions_parent");
        b.HasOne<AdminDivision>().WithMany().HasForeignKey(d => d.ParentCode).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SimulatedSmsConfiguration : IEntityTypeConfiguration<SimulatedSms>
{
    public void Configure(EntityTypeBuilder<SimulatedSms> b)
    {
        b.ToTable("simulated_sms", "sys");
        b.HasKey(s => s.Id);
        b.Property(s => s.To).HasMaxLength(20).IsRequired();
        b.Property(s => s.Content).HasMaxLength(1000).IsRequired();
        b.HasIndex(s => new { s.To, s.CreatedAt }).HasDatabaseName("ix_simulated_sms_to");
    }
}

internal sealed class SmsMessageConfiguration : IEntityTypeConfiguration<SmsMessage>
{
    public void Configure(EntityTypeBuilder<SmsMessage> b)
    {
        b.ToTable("sms_messages", "sys");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Property(s => s.Provider).HasMaxLength(30).IsRequired();
        b.Property(s => s.Phone).HasMaxLength(20).IsRequired();
        b.Property(s => s.Purpose).HasMaxLength(40).IsRequired();
        b.Property(s => s.Content).HasMaxLength(1000).IsRequired();
        b.Property(s => s.RequestId).HasMaxLength(100);
        b.Property(s => s.Status).HasConversion<string>().HasMaxLength(12);
        b.Property(s => s.Error).HasMaxLength(SmsMessage.MaxError);
        b.HasIndex(s => s.QueuedAt).HasDatabaseName("ix_sms_messages_queued");
        b.HasIndex(s => new { s.Phone, s.QueuedAt }).HasDatabaseName("ix_sms_messages_phone");
        b.HasIndex(s => new { s.Provider, s.RequestId }).HasDatabaseName("ix_sms_messages_request").HasFilter("request_id IS NOT NULL");
    }
}

internal sealed class UserIdentityConfiguration : IEntityTypeConfiguration<UserIdentity>
{
    public void Configure(EntityTypeBuilder<UserIdentity> b)
    {
        b.ToTable("user_identities", "iam");
        b.HasKey(i => i.Id);
        b.Property(i => i.Provider).HasConversion<string>().HasMaxLength(20);
        b.Property(i => i.ProviderKey).HasMaxLength(255).IsRequired();
        b.Property(i => i.Email).HasMaxLength(255);
        b.HasOne<User>().WithMany().HasForeignKey(i => i.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(i => new { i.Provider, i.ProviderKey }).IsUnique().HasDatabaseName("ux_user_identities_provider_key");
        b.HasIndex(i => i.UserId).HasDatabaseName("ix_user_identities_user");
    }
}

internal sealed class ImportJobConfiguration : IEntityTypeConfiguration<ImportJob>
{
    public void Configure(EntityTypeBuilder<ImportJob> b)
    {
        b.ToTable("import_jobs", "iam");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasMaxLength(20).IsRequired();
        b.Property(x => x.FileName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
        b.Property(x => x.Error).HasMaxLength(1000);
        b.HasIndex(x => new { x.Kind, x.CreatedAt }).HasDatabaseName("ix_import_jobs_kind");
    }
}

internal sealed class ImportJobErrorConfiguration : IEntityTypeConfiguration<ImportJobError>
{
    public void Configure(EntityTypeBuilder<ImportJobError> b)
    {
        b.ToTable("import_job_errors", "iam");
        b.HasKey(x => x.Id);
        b.Property(x => x.Message).HasMaxLength(500).IsRequired();
        b.Property(x => x.RowText).HasMaxLength(1000).IsRequired();
        b.HasOne<ImportJob>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.JobId, x.RowNumber }).HasDatabaseName("ix_import_job_errors_job");
    }
}
