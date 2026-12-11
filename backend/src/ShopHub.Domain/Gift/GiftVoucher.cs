using ShopHub.Domain.Common;

namespace ShopHub.Domain.Gift;

/// <summary>Phiếu quà tặng Công đoàn (SPEC 7.1): TLĐ issues batches of e-gift vouchers that members spend at checkout.</summary>
public enum GiftBatchStatus
{
    // Nháp: can be edited, nothing issued yet
    Draft,
    // Đã phát hành: vouchers exist; only the name / description can change
    Issued,
    // Đã thu hồi: every unused balance of the batch is void
    Revoked,
}

public enum GiftVoucherStatus
{
    Active,
    // Đã dùng hết (balance 0)
    Used,
    Revoked,
}

public enum GiftTransactionKind
{
    Spend,
    Refund,
}

public class GiftVoucherBatch : AuditableEntity
{
    public const int MaxNameLength = 200;
    public const int MaxShops = 500;

    private GiftVoucherBatch() { }

    public GiftVoucherBatch(string code, DateTimeOffset now)
    {
        Code = code;
        Status = GiftBatchStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public long FaceValue { get; private set; }
    public DateTimeOffset ValidFrom { get; private set; }
    public DateTimeOffset ValidTo { get; private set; }
    // TODO-CONFIRM (Q1): single use forfeits what is left after the first payment; multi use spends down to zero
    public bool MultiUse { get; private set; } = true;
    // Empty = every shop of the programme
    public List<Guid> ShopIds { get; private set; } = [];
    public bool NotifySms { get; private set; }
    public GiftBatchStatus Status { get; private set; }
    public int IssuedCount { get; private set; }
    public long IssuedValue { get; private set; }
    // SPEC 7.1 "số lượng": at most this many vouchers (budget = MaxVouchers × FaceValue); null = no cap (L249)
    public int? MaxVouchers { get; private set; }
    public DateTimeOffset? IssuedAt { get; private set; }
    public Guid? IssuedBy { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? RevokeReason { get; private set; }

    public void Edit(string name, string? description, long faceValue, DateTimeOffset validFrom, DateTimeOffset validTo, bool multiUse,
        IReadOnlyCollection<Guid> shopIds, bool notifySms, DateTimeOffset now, int? maxVouchers = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessRuleException("Vui lòng nhập tên đợt phát hành.");
        if (maxVouchers is < 1) throw new BusinessRuleException("Số phiếu tối đa phải từ 1 trở lên.");
        if (maxVouchers is { } cap && cap < IssuedCount)
            throw new BusinessRuleException($"Số phiếu tối đa không được thấp hơn số đã phát ({IssuedCount:N0}).");
        if (validTo <= validFrom) throw new BusinessRuleException("Thời gian kết thúc phải sau thời gian bắt đầu.");
        if (Status == GiftBatchStatus.Draft)
        {
            if (faceValue < 1_000) throw new BusinessRuleException("Mệnh giá tối thiểu 1.000 ₫.");
            if (shopIds.Count > MaxShops) throw new BusinessRuleException($"Tối đa {MaxShops} cửa hàng áp dụng.");
            FaceValue = faceValue;
            ValidFrom = validFrom;
            MultiUse = multiUse;
            ShopIds = shopIds.Distinct().ToList();
        }
        else if (Status == GiftBatchStatus.Revoked) throw new BusinessRuleException("Đợt phát hành đã thu hồi, không sửa được.");
        else if (faceValue != FaceValue || validFrom != ValidFrom || multiUse != MultiUse || !shopIds.ToHashSet().SetEquals(ShopIds))
            throw new BusinessRuleException("Đợt đã phát hành chỉ sửa được tên, mô tả, hạn dùng và tuỳ chọn gửi SMS.");
        else if (validTo < ValidTo) throw new BusinessRuleException("Đợt đã phát hành chỉ được gia hạn, không được rút ngắn hạn dùng.");
        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        ValidTo = validTo;
        NotifySms = notifySms;
        MaxVouchers = maxVouchers;
        UpdatedAt = now;
    }

    /// <summary>How many more vouchers the batch may issue; null = no cap.</summary>
    public int? Remaining => MaxVouchers is { } cap ? Math.Max(0, cap - IssuedCount) : null;

    public void RecordIssue(int count, Guid by, DateTimeOffset now)
    {
        if (Status == GiftBatchStatus.Revoked) throw new BusinessRuleException("Đợt phát hành đã thu hồi.");
        if (count <= 0) return;
        if (Remaining is { } left && count > left)
            throw new BusinessRuleException($"Đợt chỉ còn phát được {left:N0} phiếu (tối đa {MaxVouchers:N0}), không phát thêm {count:N0} phiếu.");
        Status = GiftBatchStatus.Issued;
        IssuedCount += count;
        IssuedValue = checked(IssuedValue + FaceValue * count);
        IssuedAt ??= now;
        IssuedBy ??= by;
        UpdatedAt = now;
    }

    public void Revoke(string reason, DateTimeOffset now)
    {
        if (Status == GiftBatchStatus.Revoked) throw new BusinessRuleException("Đợt phát hành đã thu hồi.");
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessRuleException("Vui lòng nhập lý do thu hồi.");
        Status = GiftBatchStatus.Revoked;
        RevokedAt = now;
        RevokeReason = reason.Trim();
        UpdatedAt = now;
    }

    public bool AppliesTo(Guid shopId) => ShopIds.Count == 0 || ShopIds.Contains(shopId);
}

public class GiftVoucher : Entity
{
    public const int CodeLength = 16;

    private GiftVoucher() { }

    public GiftVoucher(Guid batchId, string code, Guid ownerUserId, long faceValue, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        BatchId = batchId;
        Code = code;
        OwnerUserId = ownerUserId;
        FaceValue = faceValue;
        Balance = faceValue;
        ExpiresAt = expiresAt;
        Status = GiftVoucherStatus.Active;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid BatchId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public Guid OwnerUserId { get; private set; }
    public long FaceValue { get; private set; }
    public long Balance { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public GiftVoucherStatus Status { get; private set; }
    public DateTimeOffset? FirstUsedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    /// <summary>xmin: a write based on a stale read (e.g. a spend racing a batch revoke) is refused instead of undoing it (L245).</summary>
    public uint Version { get; private set; }

    public bool IsUsable(DateTimeOffset now) => Status == GiftVoucherStatus.Active && Balance > 0 && ExpiresAt > now;

    /// <summary>Takes <paramref name="amount"/> off; a single-use voucher is spent whole whatever is left.</summary>
    public long Spend(long amount, bool multiUse, DateTimeOffset now)
    {
        if (!IsUsable(now)) throw new BusinessRuleException($"Phiếu quà tặng {Code} không còn dùng được.");
        if (amount <= 0 || amount > Balance) throw new BusinessRuleException($"Số dư phiếu quà tặng {Code} không đủ.");
        Balance = multiUse ? Balance - amount : 0;
        FirstUsedAt ??= now;
        if (Balance == 0) Status = GiftVoucherStatus.Used;
        UpdatedAt = now;
        return amount;
    }

    /// <summary>
    /// Gives back a refund. TODO-CONFIRM (Q3): an expired voucher gets <paramref name="graceDays"/> more days so the
    /// member can still use what came back.
    /// </summary>
    public void Refund(long amount, int graceDays, DateTimeOffset now)
    {
        if (amount <= 0) return;
        Balance = Math.Min(FaceValue, checked(Balance + amount));
        if (Status == GiftVoucherStatus.Used) Status = GiftVoucherStatus.Active;
        if (ExpiresAt <= now && graceDays > 0) ExpiresAt = now.AddDays(graceDays);
        UpdatedAt = now;
    }

    /// <summary>The balance recomputed from the voucher's transactions (GiftBalanceCheckService, L248).</summary>
    public void CorrectBalance(long balance, DateTimeOffset now)
    {
        if (balance < 0 || balance > FaceValue) throw new BusinessRuleException("Số dư phiếu quà tặng không hợp lệ.");
        Balance = balance;
        if (Status == GiftVoucherStatus.Used && Balance > 0) Status = GiftVoucherStatus.Active;
        else if (Status == GiftVoucherStatus.Active && Balance == 0) Status = GiftVoucherStatus.Used;
        UpdatedAt = now;
    }

    public void Revoke(DateTimeOffset now)
    {
        if (Status == GiftVoucherStatus.Revoked) return;
        Status = GiftVoucherStatus.Revoked;
        UpdatedAt = now;
    }
}

/// <summary>Every movement of a voucher balance: spent on an order, or given back when it is cancelled / returned.</summary>
public class GiftVoucherTransaction : Entity
{
    private GiftVoucherTransaction() { }

    public GiftVoucherTransaction(Guid voucherId, GiftTransactionKind kind, long amount, Guid orderId, Guid shopId, Guid actorUserId,
        Guid? placedByUserId, string note, DateTimeOffset now, long forfeited = 0)
    {
        if (forfeited < 0) throw new BusinessRuleException("Số tiền bỏ không hợp lệ.");
        VoucherId = voucherId;
        Forfeited = forfeited;
        Kind = kind;
        Amount = amount;
        OrderId = orderId;
        ShopId = shopId;
        ActorUserId = actorUserId;
        PlacedByUserId = placedByUserId;
        Note = note;
        CreatedAt = now;
    }

    public Guid VoucherId { get; private set; }
    public GiftTransactionKind Kind { get; private set; }
    // Always positive; the kind says which way it went
    public long Amount { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ShopId { get; private set; }
    public Guid ActorUserId { get; private set; }
    // UC53: the union officer who placed the order for the voucher's owner
    public Guid? PlacedByUserId { get; private set; }
    public string Note { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    // A single-use voucher: on a Spend, what was left and given up with the payment; on a Refund, what of it came back
    // because the order was given back whole (L247). Never money of the shop: reports keep reading Amount only.
    public long Forfeited { get; private set; }
}

/// <summary>TLĐ's reconciliation of a period with one shop (SPEC 7.1 "đối soát"): the value of vouchers spent there.</summary>
public class GiftSettlement : Entity
{
    private GiftSettlement() { }

    public GiftSettlement(Guid shopId, DateOnly from, DateOnly to, long spent, long refunded, int orders, Guid by, DateTimeOffset now)
    {
        if (to < from) throw new BusinessRuleException("Kỳ đối soát không hợp lệ.");
        ShopId = shopId;
        PeriodFrom = from;
        PeriodTo = to;
        Spent = spent;
        Refunded = refunded;
        Orders = orders;
        CreatedBy = by;
        CreatedAt = now;
    }

    public Guid ShopId { get; private set; }
    public DateOnly PeriodFrom { get; private set; }
    public DateOnly PeriodTo { get; private set; }
    public long Spent { get; private set; }
    public long Refunded { get; private set; }
    public long Net => Spent - Refunded;
    public int Orders { get; private set; }
    public bool IsPaid { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public Guid? PaidBy { get; private set; }
    public string? PaymentReference { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public void MarkPaid(string reference, Guid by, DateTimeOffset now)
    {
        if (IsPaid) throw new BusinessRuleException("Kỳ đối soát này đã được đánh dấu thanh toán.");
        if (string.IsNullOrWhiteSpace(reference)) throw new BusinessRuleException("Vui lòng nhập số chứng từ / tham chiếu chuyển khoản.");
        IsPaid = true;
        PaidAt = now;
        PaidBy = by;
        PaymentReference = reference.Trim();
    }
}
