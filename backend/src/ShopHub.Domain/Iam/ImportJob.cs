using ShopHub.Domain.Common;

namespace ShopHub.Domain.Iam;

public enum ImportJobStatus { Queued, Running, Completed, Failed }

public static class ImportJobKinds
{
    public const string Members = "MEMBERS";
}

/// <summary>
/// SPEC 8: a large import run in the background (300.000 tài khoản đoàn viên) — the uploaded file until it has been
/// read, progress for the realtime bar, and the totals of the result. Row errors are <see cref="ImportJobError"/>.
/// </summary>
public class ImportJob : Entity
{
    private ImportJob() { }

    public ImportJob(string kind, string fileName, byte[] input, bool sendInvites, Guid? createdBy, DateTimeOffset now)
    {
        Kind = kind;
        FileName = fileName.Length > 200 ? fileName[..200] : fileName;
        Input = input;
        SendInvites = sendInvites;
        CreatedBy = createdBy;
        CreatedAt = now;
        Status = ImportJobStatus.Queued;
    }

    public string Kind { get; private set; } = string.Empty;
    public string FileName { get; private set; } = string.Empty;
    // The uploaded file, dropped once the job has finished
    public byte[]? Input { get; private set; }
    // Gửi SMS mời kích hoạt to every account created (counts against the SMS package)
    public bool SendInvites { get; private set; }
    public ImportJobStatus Status { get; private set; }
    public int Total { get; private set; }
    public int Processed { get; private set; }
    public int Succeeded { get; private set; }
    public int Failed { get; private set; }
    public string? Error { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    public bool Start(DateTimeOffset now)
    {
        if (Status != ImportJobStatus.Queued) return false;
        Status = ImportJobStatus.Running;
        StartedAt = now;
        return true;
    }

    public void Progress(int total, int processed, int succeeded, int failed)
    {
        Total = total;
        Processed = processed;
        Succeeded = succeeded;
        Failed = failed;
    }

    public void Complete(DateTimeOffset now)
    {
        Status = ImportJobStatus.Completed;
        FinishedAt = now;
        Input = null;
    }

    public void Fail(string error, DateTimeOffset now)
    {
        Status = ImportJobStatus.Failed;
        Error = error.Length > 1000 ? error[..1000] : error;
        FinishedAt = now;
        Input = null;
    }
}

/// <summary>One rejected row of an import with the reason (the "file lỗi" the admin downloads).</summary>
public class ImportJobError : Entity
{
    private ImportJobError() { }

    public ImportJobError(Guid jobId, int rowNumber, string message, string rowText)
    {
        JobId = jobId;
        RowNumber = rowNumber;
        Message = message;
        RowText = rowText.Length > 1000 ? rowText[..1000] : rowText;
    }

    public Guid JobId { get; private set; }
    public int RowNumber { get; private set; }
    public string Message { get; private set; } = string.Empty;
    // The row as read (CCCD masked), to correct and import again
    public string RowText { get; private set; } = string.Empty;
}
