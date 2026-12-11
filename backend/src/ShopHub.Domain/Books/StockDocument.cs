using ShopHub.Domain.Common;

namespace ShopHub.Domain.Books;

/// <summary>Chứng từ kho của cửa hàng (UC23 nhập hàng, UC24 xuất bán, UC25 trả hàng).</summary>
public enum StockDocumentKind
{
    // Phiếu nhập: goods from a supplier — stock +, shop owes the supplier
    Receipt,
    // Phiếu xuất bán: counter / wholesale sale (or an online order, documentary only) — stock −, the customer owes the shop
    SalesInvoice,
    // Phiếu trả hàng (khách trả): stock +, the shop owes the customer back
    CustomerReturn,
    // Phiếu trả hàng NCC: stock −, the supplier owes the shop back
    SupplierReturn,
}

public enum DocumentStatus
{
    // Chờ duyệt: the only state that can be edited or deleted
    Pending,
    Approved,
    Cancelled,
}

/// <summary>
/// A shop's stock document. Approval moves the stock (InventoryMovement), the average cost (receipts) and the debt ledger
/// in one transaction; online orders and return requests from the market get an approved copy for the books
/// (<see cref="IsOnline"/>) without moving stock again — the order flow already did.
/// </summary>
public class StockDocument : AuditableEntity
{
    public const int MaxLines = 500;

    private readonly List<StockDocumentLine> _lines = [];

    private StockDocument() { }

    public StockDocument(Guid shopId, StockDocumentKind kind, string number)
    {
        ShopId = shopId;
        Kind = kind;
        Number = number;
    }

    public Guid ShopId { get; private set; }
    public StockDocumentKind Kind { get; private set; }
    public string Number { get; private set; } = string.Empty;
    public DateOnly DocumentDate { get; private set; }
    public Guid? BranchId { get; private set; }
    public Guid? ShelfId { get; private set; }
    public Guid? PartnerId { get; private set; }
    // Returns: the receipt / invoice the goods came on
    public Guid? SourceDocumentId { get; private set; }
    public Guid? OrderId { get; private set; }
    public Guid? ReturnRequestId { get; private set; }
    public bool IsOnline { get; private set; }
    // UC27 doanh thu nhân viên: who sold (defaults to who wrote the document)
    public Guid? StaffId { get; private set; }
    public string? Note { get; private set; }
    public DocumentStatus Status { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public Guid? ApprovedBy { get; private set; }

    /// <summary>xmin: two approvals (or an approval and an edit) of one document cannot both win (Phase 17 item 14).</summary>
    public uint Version { get; private set; }
    public long Subtotal { get; private set; }
    public long DiscountTotal { get; private set; }
    public long VatTotal { get; private set; }
    public long Total { get; private set; }
    public IReadOnlyList<StockDocumentLine> Lines => _lines;

    /// <summary>Stock goes in (+1) or out (−1) when the document is approved.</summary>
    public int Direction => Kind is StockDocumentKind.Receipt or StockDocumentKind.CustomerReturn ? 1 : -1;

    /// <summary>What the partner owes the shop because of this document (+ phải thu, − phải trả).</summary>
    public long DebtAmount => Kind switch
    {
        StockDocumentKind.SalesInvoice or StockDocumentKind.SupplierReturn => Total,
        _ => -Total,
    };

    public void Edit(DateOnly date, Guid? branchId, Guid? shelfId, Guid? partnerId, Guid? sourceDocumentId, Guid? staffId, string? note,
        IEnumerable<StockDocumentLine> lines)
    {
        if (Status != DocumentStatus.Pending) throw new BusinessRuleException("Chỉ sửa được phiếu đang chờ duyệt.");
        var list = lines.ToList();
        if (list.Count == 0) throw new BusinessRuleException("Phiếu phải có ít nhất một dòng hàng.");
        if (list.Count > MaxLines) throw new BusinessRuleException($"Một phiếu tối đa {MaxLines} dòng hàng.");
        if (Kind is StockDocumentKind.Receipt or StockDocumentKind.SupplierReturn && partnerId is null)
            throw new BusinessRuleException("Vui lòng chọn nhà cung cấp.");
        DocumentDate = date;
        BranchId = branchId;
        ShelfId = shelfId;
        PartnerId = partnerId;
        SourceDocumentId = sourceDocumentId;
        StaffId = staffId;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        _lines.Clear();
        _lines.AddRange(list);
        Subtotal = list.Sum(l => l.Quantity * l.UnitPrice);
        DiscountTotal = list.Sum(l => l.DiscountAmount);
        VatTotal = list.Sum(l => l.VatAmount);
        Total = list.Sum(l => l.LineTotal);
    }

    /// <summary>An online order / return request copied into the books, approved at once (stock already moved by the order flow).</summary>
    public void MarkOnline(Guid? orderId, Guid? returnRequestId, DateTimeOffset now)
    {
        IsOnline = true;
        OrderId = orderId;
        ReturnRequestId = returnRequestId;
        Status = DocumentStatus.Approved;
        ApprovedAt = now;
    }

    public void Approve(Guid? by, DateTimeOffset now)
    {
        if (Status != DocumentStatus.Pending) throw new BusinessRuleException("Phiếu không ở trạng thái chờ duyệt.");
        Status = DocumentStatus.Approved;
        ApprovedAt = now;
        ApprovedBy = by;
    }

    public void Cancel()
    {
        if (Status != DocumentStatus.Pending) throw new BusinessRuleException("Chỉ huỷ được phiếu đang chờ duyệt.");
        Status = DocumentStatus.Cancelled;
    }
}

public class StockDocumentLine : Entity
{
    private StockDocumentLine() { }

    public StockDocumentLine(Guid skuId, Guid productId, string name, string? skuCode, string? variant, int quantity, long unitPrice,
        long discountAmount, int vatRateBp)
    {
        if (quantity <= 0) throw new BusinessRuleException("Số lượng phải lớn hơn 0.");
        if (unitPrice < 0) throw new BusinessRuleException("Đơn giá không được âm.");
        if (vatRateBp is < 0 or > 10_000) throw new BusinessRuleException("Thuế suất VAT từ 0 đến 100%.");
        var gross = quantity * unitPrice;
        if (discountAmount < 0 || discountAmount > gross) throw new BusinessRuleException("Chiết khấu không hợp lệ.");
        SkuId = skuId;
        ProductId = productId;
        Name = name;
        SkuCode = skuCode;
        Variant = variant;
        Quantity = quantity;
        UnitPrice = unitPrice;
        DiscountAmount = discountAmount;
        VatRateBp = vatRateBp;
        // VAT on the amount after discount, rounded to the dong
        VatAmount = (long)Math.Round((gross - discountAmount) * vatRateBp / 10_000m, MidpointRounding.AwayFromZero);
        LineTotal = gross - discountAmount + VatAmount;
    }

    public Guid DocumentId { get; private set; }
    public Guid SkuId { get; private set; }
    public Guid ProductId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? SkuCode { get; private set; }
    public string? Variant { get; private set; }
    public int Quantity { get; private set; }
    public long UnitPrice { get; private set; }
    public long DiscountAmount { get; private set; }
    public int VatRateBp { get; private set; }
    public long VatAmount { get; private set; }
    public long LineTotal { get; private set; }
    // Average cost of the SKU when the document was approved (cost of goods sold / returned), 4 decimals
    public decimal UnitCost { get; private set; }

    public void SetUnitCost(decimal cost) => UnitCost = cost;
}

/// <summary>UC20 phiếu thu / UC21 phiếu chi.</summary>
public enum CashVoucherKind
{
    Receipt,
    Payment,
}

public enum CashMethod
{
    Cash,
    BankTransfer,
}

public class CashVoucher : AuditableEntity
{
    private CashVoucher() { }

    public CashVoucher(Guid shopId, CashVoucherKind kind, string number)
    {
        ShopId = shopId;
        Kind = kind;
        Number = number;
    }

    public Guid ShopId { get; private set; }
    public CashVoucherKind Kind { get; private set; }
    public string Number { get; private set; } = string.Empty;
    public DateOnly VoucherDate { get; private set; }
    public Guid? PartnerId { get; private set; }
    // Người nộp (thu) / người nhận (chi)
    public string? PersonName { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public long Amount { get; private set; }
    public CashMethod Method { get; private set; }
    // Chứng từ gốc: an order code or a stock document number
    public string? SourceRef { get; private set; }
    public string? AttachmentUrl { get; private set; }
    public string? Note { get; private set; }
    public DocumentStatus Status { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public Guid? ApprovedBy { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }
    public Guid? CancelledBy { get; private set; }
    public string? CancelReason { get; private set; }

    /// <summary>xmin: an approval and an edit at the same moment cannot both win (L262).</summary>
    public uint Version { get; private set; }

    public const int MaxCancelReasonLength = 300;

    /// <summary>Thu from a partner lowers what they owe the shop; chi to a partner raises it.</summary>
    public long DebtAmount => Kind == CashVoucherKind.Receipt ? -Amount : Amount;

    public void Edit(DateOnly date, Guid? partnerId, string? personName, string reason, long amount, CashMethod method, string? sourceRef,
        string? attachmentUrl, string? note)
    {
        if (Status != DocumentStatus.Pending) throw new BusinessRuleException("Chỉ sửa được phiếu đang chờ duyệt.");
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessRuleException("Vui lòng nhập lý do.");
        if (amount <= 0) throw new BusinessRuleException("Số tiền phải lớn hơn 0.");
        VoucherDate = date;
        PartnerId = partnerId;
        PersonName = string.IsNullOrWhiteSpace(personName) ? null : personName.Trim();
        Reason = reason.Trim();
        Amount = amount;
        Method = method;
        SourceRef = string.IsNullOrWhiteSpace(sourceRef) ? null : sourceRef.Trim();
        AttachmentUrl = string.IsNullOrWhiteSpace(attachmentUrl) ? null : attachmentUrl.Trim();
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public void Approve(Guid? by, DateTimeOffset now)
    {
        if (Status != DocumentStatus.Pending) throw new BusinessRuleException("Phiếu không ở trạng thái chờ duyệt.");
        Status = DocumentStatus.Approved;
        ApprovedAt = now;
        ApprovedBy = by;
    }

    /// <summary>Huỷ phiếu đã duyệt: the voucher stays on file as cancelled; the caller posts the reversing debt entry.</summary>
    public void CancelApproved(Guid? by, string reason, DateTimeOffset now)
    {
        if (Status != DocumentStatus.Approved) throw new BusinessRuleException("Chỉ huỷ được phiếu đã duyệt; phiếu chờ duyệt thì xoá.");
        reason = reason?.Trim() ?? string.Empty;
        if (reason.Length == 0) throw new BusinessRuleException("Vui lòng nhập lý do huỷ phiếu.");
        if (reason.Length > MaxCancelReasonLength) throw new BusinessRuleException($"Lý do huỷ tối đa {MaxCancelReasonLength} ký tự.");
        Status = DocumentStatus.Cancelled;
        CancelledAt = now;
        CancelledBy = by;
        CancelReason = reason;
    }
}

/// <summary>
/// UC22 sổ công nợ: one row per approved document touching a partner. Amount &gt; 0 raises what the partner owes the shop
/// (phải thu), &lt; 0 lowers it / raises what the shop owes (phải trả).
/// </summary>
public class DebtEntry : Entity
{
    private DebtEntry() { }

    public DebtEntry(Guid shopId, Guid partnerId, DateOnly entryDate, string sourceType, Guid sourceId, string number, string description, long amount,
        DateTimeOffset now)
    {
        ShopId = shopId;
        PartnerId = partnerId;
        EntryDate = entryDate;
        SourceType = sourceType;
        SourceId = sourceId;
        Number = number;
        Description = description;
        Amount = amount;
        CreatedAt = now;
    }

    public Guid ShopId { get; private set; }
    public Guid PartnerId { get; private set; }
    public DateOnly EntryDate { get; private set; }
    public string SourceType { get; private set; } = string.Empty;
    public Guid SourceId { get; private set; }
    public string Number { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public long Amount { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
