using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Common;
using ShopHub.Domain.SystemConfig;

namespace ShopHub.Application.Features.SystemConfig;

/// <param name="Version">xmin seen by the editor; a stale value yields 409 instead of overwriting someone else's change.</param>
public record UpdateSystemParameterCommand(string Key, string Value, uint? Version) : IRequest<SystemParameterDto>;

public sealed class UpdateSystemParameterValidator : AbstractValidator<UpdateSystemParameterCommand>
{
    public UpdateSystemParameterValidator()
    {
        RuleFor(x => x.Key).NotEmpty().WithMessage("Thiếu mã tham số.");
        RuleFor(x => x.Value)
            .NotNull().WithMessage("Giá trị không được để trống.")
            .MaximumLength(4000).WithMessage("Giá trị tối đa 4.000 ký tự.");
    }
}

public sealed class UpdateSystemParameterHandler(
    IApplicationDbContext db,
    ISystemParameters parameters,
    IOutbox outbox,
    IJobScheduler jobScheduler) : IRequestHandler<UpdateSystemParameterCommand, SystemParameterDto>
{
    public async Task<SystemParameterDto> Handle(UpdateSystemParameterCommand request, CancellationToken ct)
    {
        var key = request.Key.Trim().ToUpperInvariant();
        var parameter = await db.SystemParameters.FirstOrDefaultAsync(p => p.Key == key, ct)
            ?? throw new NotFoundException($"Không tìm thấy tham số {key}.");

        if (request.Version is { } version && version != parameter.Version)
            throw new ConflictException("Tham số vừa được người khác sửa. Vui lòng tải lại rồi thử lần nữa.", "STALE_VERSION");

        // Type check needs the stored data type, so it lives here rather than in the validator
        var error = SystemParameter.Validate(parameter.DataType, request.Value)
                    ?? (parameter.DataType == ParameterDataType.Int ? ParameterRanges.Validate(key, request.Value) : null)
                    ?? (key == ParameterKeys.SiteMode && !SiteMode.IsValid(request.Value) ? "Chế độ chạy chỉ nhận \"demo\" hoặc \"live\"." : null);
        if (error is not null) throw new ValidationException([new ValidationFailure("value", error)]);

        parameter.SetValue(request.Value);
        // UC09: the Chợ Tết prices follow the programme dates (checked here, so a start after the end is refused)
        if (key is ParameterKeys.ProgramTetStart or ParameterKeys.ProgramTetEnd)
        {
            try { await Seller.TetPeriod.ApplyAsync(db, new PendingParameters(parameters, key, request.Value), outbox, ct); }
            catch (BusinessRuleException ex) { throw new ValidationException([new ValidationFailure("value", ex.Message)]); }
        }
        outbox.Enqueue(OutboxTypes.SystemParameterChanged, new SystemParameterChangedPayload(key));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Tham số vừa được người khác sửa. Vui lòng tải lại rồi thử lần nữa.", "STALE_VERSION");
        }

        parameters.Invalidate(key);
        // Schedule changes take effect immediately, without waiting for a restart
        if (parameter.Group == ParameterGroups.Job) await jobScheduler.RegisterRecurringJobsAsync(ct);

        return new SystemParameterDto(parameter.Key, parameter.Value, parameter.DataType.ToString(), parameter.Group,
            parameter.Name, parameter.Description, parameter.Version, parameter.UpdatedAt, parameter.Id);
    }
}

/// <summary>The parameters as they will be once the value being saved is committed.</summary>
internal sealed class PendingParameters(ISystemParameters inner, string key, string value) : ISystemParameters
{
    public Task<string> GetStringAsync(string k, CancellationToken ct = default) => k == key ? Task.FromResult(value) : inner.GetStringAsync(k, ct);
    public Task<long> GetIntAsync(string k, CancellationToken ct = default) => inner.GetIntAsync(k, ct);
    public Task<bool> GetBoolAsync(string k, CancellationToken ct = default) => inner.GetBoolAsync(k, ct);
    public void Invalidate(string? k = null) => inner.Invalidate(k);
}
