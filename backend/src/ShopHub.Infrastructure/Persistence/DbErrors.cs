using Microsoft.EntityFrameworkCore;
using Npgsql;
using ShopHub.Application.Common;

namespace ShopHub.Infrastructure.Persistence;

/// <summary>
/// The one place that turns a PostgreSQL error into what the caller is told (L147 / L153). Constraint violations are the
/// user's or a parallel request's doing → 409 with an error code; a deadlock or serialization failure means two writers
/// met → 409 <see cref="ConflictCodes.ConcurrentUpdate"/>, which commands marked <see cref="IRetryOnConcurrentUpdate"/>
/// re-run a few times before the caller ever sees it. Used by SaveChanges, raw SQL, advisory locks, COMMIT and, for
/// anything that still slips through (ExecuteUpdate…), the API's exception handler.
/// </summary>
public static class DbErrors
{
    public static ConflictException? ToConflict(Exception ex) => ex switch
    {
        ConflictException => null,
        PostgresException pg => ToConflict(pg),
        DbUpdateException { InnerException: PostgresException pg } => ToConflict(pg),
        InvalidOperationException { InnerException: PostgresException pg } => ToConflict(pg),
        _ => null,
    };

    public static ConflictException? ToConflict(PostgresException pg) => pg.SqlState switch
    {
        PostgresErrorCodes.CheckViolation => new ConflictException(pg.ConstraintName switch
        {
            "ck_skus_stock" or "ck_skus_reserved" => "Tồn kho không đủ hoặc thấp hơn số đang giữ cho đơn.",
            "ck_vouchers_quota" => "Voucher đã hết lượt sử dụng.",
            "ck_ledger_accounts_balance" => "Số dư không đủ.",
            "ck_flash_sale_items_sold" => "Suất Flash Sale đã hết.",
            _ => "Dữ liệu vi phạm ràng buộc, vui lòng kiểm tra lại.",
        }, ConflictCodes.CheckViolation) { Constraint = pg.ConstraintName },
        PostgresErrorCodes.ExclusionViolation => new ConflictException(pg.ConstraintName == "ex_price_programs_sku_period"
            ? "Có phân loại đang nằm trong một chương trình giá khác (giảm giá / Flash Sale) trùng thời gian."
            : "Dữ liệu trùng thời gian với bản ghi khác.", ConflictCodes.ExclusionViolation) { Constraint = pg.ConstraintName },
        PostgresErrorCodes.UniqueViolation => new ConflictException(
            ShopHubDbContext.UniqueMessage(pg.ConstraintName) ?? "Dữ liệu bị trùng, vui lòng kiểm tra lại.", ConflictCodes.UniqueViolation)
            { Constraint = pg.ConstraintName },
        PostgresErrorCodes.ForeignKeyViolation => new ConflictException(
            "Dữ liệu liên quan đã thay đổi hoặc không còn, vui lòng tải lại rồi thử lại.", ConflictCodes.ForeignKeyViolation) { Constraint = pg.ConstraintName },
        PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure => new ConflictException(
            "Có thao tác khác đang xử lý cùng dữ liệu, vui lòng thử lại.", ConflictCodes.ConcurrentUpdate),
        _ => null,
    };

    public static async Task MapAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex) when (ToConflict(ex) is { } conflict)
        {
            throw conflict;
        }
    }

    public static async Task<T> MapAsync<T>(Func<Task<T>> work)
    {
        try
        {
            return await work();
        }
        catch (Exception ex) when (ToConflict(ex) is { } conflict)
        {
            throw conflict;
        }
    }
}
