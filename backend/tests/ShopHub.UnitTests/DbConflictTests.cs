using System.Reflection;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using ShopHub.Api.ErrorHandling;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.UnitTests;

/// <summary>
/// L147 / L153 follow-up (Phase 15 C1): every PostgreSQL conflict — wherever it is thrown — is a 409 with an error code,
/// and database-only commands are re-run a bounded number of times when they lose a deadlock.
/// </summary>
public class DbConflictTests
{
    private static PostgresException Pg(string sqlState, string? constraint = null) =>
        new("boom", "ERROR", "ERROR", sqlState, constraintName: constraint);

    [Theory]
    [InlineData(PostgresErrorCodes.DeadlockDetected, ConflictCodes.ConcurrentUpdate)]
    [InlineData(PostgresErrorCodes.SerializationFailure, ConflictCodes.ConcurrentUpdate)]
    [InlineData(PostgresErrorCodes.UniqueViolation, ConflictCodes.UniqueViolation)]
    [InlineData(PostgresErrorCodes.ExclusionViolation, ConflictCodes.ExclusionViolation)]
    [InlineData(PostgresErrorCodes.CheckViolation, ConflictCodes.CheckViolation)]
    [InlineData(PostgresErrorCodes.ForeignKeyViolation, ConflictCodes.ForeignKeyViolation)]
    public void Postgres_conflicts_map_to_a_coded_409_raw_or_wrapped(string sqlState, string code)
    {
        DbErrors.ToConflict(Pg(sqlState))!.Code.Should().Be(code);
        DbErrors.ToConflict(new DbUpdateException("save", Pg(sqlState)))!.Code.Should().Be(code);
        DbErrors.ToConflict(new InvalidOperationException("commit", Pg(sqlState)))!.Code.Should().Be(code);
    }

    [Fact]
    public void Other_database_errors_are_left_alone()
    {
        DbErrors.ToConflict(Pg(PostgresErrorCodes.NotNullViolation)).Should().BeNull("một lỗi lập trình vẫn là 500 và được ghi log");
        DbErrors.ToConflict(new InvalidOperationException("x")).Should().BeNull();
        DbErrors.ToConflict(Pg(PostgresErrorCodes.ExclusionViolation, "ex_price_programs_sku_period"))!.Message.Should().Contain("chương trình giá khác");
    }

    [Fact]
    public async Task A_deadlock_thrown_outside_SaveChanges_is_a_409_with_its_code_and_a_trace_id()
    {
        // Red before the fix: a raw 40P01 (advisory lock, COMMIT, ExecuteUpdate…) fell through to the 500 branch
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        await new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance).TryHandleAsync(context, Pg(PostgresErrorCodes.DeadlockDetected), default);

        context.Response.StatusCode.Should().Be(StatusCodes.Status409Conflict);
        var body = Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
        body.Should().Contain("\"code\":\"CONCURRENT_UPDATE\"").And.Contain("\"traceId\":").And.Contain("\"success\":false");
    }

    [Fact]
    public async Task A_retriable_command_that_loses_a_deadlock_runs_again_up_to_three_times()
    {
        var db = FakeDb.Create();
        var behavior = new ConcurrentUpdateRetryBehavior<Retriable, int>(db);
        var runs = 0;
        var result = await behavior.Handle(new Retriable(), () => ++runs < 3 ? throw Concurrent() : Task.FromResult(runs), default);
        result.Should().Be(3);
        ((FakeDb)(object)db).Cleared.Should().Be(2, "thay đổi đang theo dõi của lượt hỏng bị bỏ");

        runs = 0;
        var always = () => behavior.Handle(new Retriable(), () => { runs++; throw Concurrent(); }, default);
        (await always.Should().ThrowAsync<ConflictException>()).Which.Code.Should().Be(ConflictCodes.ConcurrentUpdate);
        runs.Should().Be(ConcurrentUpdateRetryBehavior<Retriable, int>.Attempts, "thử lại có giới hạn");
    }

    [Fact]
    public async Task Commands_not_marked_retriable_and_other_conflicts_are_not_retried()
    {
        var db = FakeDb.Create();
        var runs = 0;
        var plain = () => new ConcurrentUpdateRetryBehavior<Plain, int>(db).Handle(new Plain(), () => { runs++; throw Concurrent(); }, default);
        await plain.Should().ThrowAsync<ConflictException>();
        runs.Should().Be(1, "lệnh có tác dụng ngoài CSDL (SMS, Redis…) không tự chạy lại");

        runs = 0;
        var unique = () => new ConcurrentUpdateRetryBehavior<Retriable, int>(db).Handle(new Retriable(), () =>
        {
            runs++;
            throw new ConflictException("trùng", ConflictCodes.UniqueViolation);
        }, default);
        await unique.Should().ThrowAsync<ConflictException>();
        runs.Should().Be(1, "vi phạm ràng buộc là câu trả lời thật, không thử lại");
    }

    private static ConflictException Concurrent() => DbErrors.ToConflict(Pg(PostgresErrorCodes.DeadlockDetected))!;

    public sealed record Retriable : IRetryOnConcurrentUpdate;

    public sealed record Plain;

    /// <summary>Only what the behaviour touches: InTransaction and ClearTracking.</summary>
    public class FakeDb : DispatchProxy
    {
        public int Cleared { get; private set; }

        public static IApplicationDbContext Create() => Create<IApplicationDbContext, FakeDb>();

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method?.Name)
            {
                case "get_InTransaction":
                    return false;
                case "ClearTracking":
                    Cleared++;
                    return null;
                default:
                    throw new NotSupportedException(method?.Name);
            }
        }
    }
}
