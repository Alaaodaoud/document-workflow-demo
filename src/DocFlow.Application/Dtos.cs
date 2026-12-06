using System.ComponentModel.DataAnnotations;
using DocFlow.Domain;

namespace DocFlow.Application;

public sealed record UploadDocumentCommand(
    string Title,
    DocumentCategory Category,
    string SubmittedBy,
    string FileName,
    Stream Content);

public sealed record StartReviewRequest(
    [Required, StringLength(80, MinimumLength = 2)] string Reviewer);

public sealed record DecisionRequest(
    [Required, StringLength(80, MinimumLength = 2)] string DecidedBy,
    [StringLength(500)] string? Comment);

public sealed record DocumentSummaryDto(
    Guid Id,
    string Title,
    DocumentCategory Category,
    DocumentStatus Status,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string SubmittedBy,
    string? Reviewer,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record DocumentEventDto(
    DocumentStatus From,
    DocumentStatus To,
    string Actor,
    DateTimeOffset At,
    string? Comment,
    string? StampCode);

public sealed record DocumentDto(
    Guid Id,
    string Title,
    DocumentCategory Category,
    DocumentStatus Status,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string ContentSha256,
    string SubmittedBy,
    string? Reviewer,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? StampCode,
    IReadOnlyList<DocumentEventDto> History);

/// <summary>Result of re-checking a decision: was the record altered, and is the stored file still the one that was approved?</summary>
public sealed record VerificationDto(
    Guid DocumentId,
    DocumentStatus Status,
    bool HasDecision,
    string? StampCode,
    bool StampValid,
    bool ContentIntact);

public sealed record DownloadResult(Stream Content, string FileName, string ContentType);

internal static class Mapping
{
    public static DocumentSummaryDto ToSummary(this Document d) =>
        new(d.Id, d.Title, d.Category, d.Status, d.OriginalFileName, d.ContentType, d.SizeBytes, d.SubmittedBy, d.Reviewer, d.CreatedAt, d.UpdatedAt);

    public static DocumentDto ToDto(this Document d) =>
        new(
            d.Id, d.Title, d.Category, d.Status, d.OriginalFileName, d.ContentType, d.SizeBytes, d.ContentSha256,
            d.SubmittedBy, d.Reviewer, d.CreatedAt, d.UpdatedAt,
            d.Decision?.Stamp is { } stamp ? ApprovalStamp.ToDisplayCode(stamp) : null,
            d.Events.Select(e => new DocumentEventDto(e.From, e.To, e.Actor, e.At, e.Comment, e.Stamp is null ? null : ApprovalStamp.ToDisplayCode(e.Stamp))).ToList());
}
