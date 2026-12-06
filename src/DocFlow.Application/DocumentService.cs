using System.Security.Cryptography;
using DocFlow.Domain;

namespace DocFlow.Application;

public sealed class DocumentService
{
    private const int MaxPageSize = 100;

    private readonly IDocumentRepository _documents;
    private readonly IFileStore _files;
    private readonly IUnitOfWork _unitOfWork;
    private readonly UploadPolicy _policy;
    private readonly TimeProvider _time;

    public DocumentService(IDocumentRepository documents, IFileStore files, IUnitOfWork unitOfWork, UploadPolicy policy, TimeProvider time)
    {
        _documents = documents;
        _files = files;
        _unitOfWork = unitOfWork;
        _policy = policy;
        _time = time;
    }

    public async Task<DocumentDto> UploadAsync(UploadDocumentCommand command, CancellationToken cancellationToken)
    {
        var bytes = await ReadLimitedAsync(command.Content, cancellationToken);
        var fileName = Document.SanitizeFileName(command.FileName);
        var contentType = FileTypeDetector.Detect(fileName, bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        // The storage name is random. The user's file name is only ever kept as display text.
        var storageKey = Guid.NewGuid().ToString("N");

        // Build the entity first: it validates title, submitter and category before anything is written to disk.
        var document = new Document(command.Title, command.Category, fileName, contentType, bytes.Length, hash, storageKey, command.SubmittedBy, _time.GetUtcNow());

        await _files.SaveAsync(storageKey, new MemoryStream(bytes, writable: false), cancellationToken);
        try
        {
            _documents.Add(document);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Do not leave an orphan file behind when the database write fails.
            await _files.DeleteAsync(storageKey, CancellationToken.None);
            throw;
        }

        return document.ToDto();
    }

    public async Task<PagedResult<DocumentSummaryDto>> ListAsync(DocumentQuery query, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var (items, total) = await _documents.QueryAsync(query with { Page = page, PageSize = pageSize }, cancellationToken);
        return new PagedResult<DocumentSummaryDto>(items.Select(d => d.ToSummary()).ToList(), total, page, pageSize);
    }

    public async Task<DocumentDto> GetAsync(Guid id, CancellationToken cancellationToken) =>
        (await LoadAsync(id, cancellationToken)).ToDto();

    public async Task<IReadOnlyList<DocumentEventDto>> GetHistoryAsync(Guid id, CancellationToken cancellationToken) =>
        (await LoadAsync(id, cancellationToken)).ToDto().History;

    public async Task<DocumentDto> StartReviewAsync(Guid id, StartReviewRequest request, CancellationToken cancellationToken)
    {
        var document = await LoadAsync(id, cancellationToken);
        document.StartReview(request.Reviewer, _time.GetUtcNow());
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return document.ToDto();
    }

    public async Task<DocumentDto> ApproveAsync(Guid id, DecisionRequest request, CancellationToken cancellationToken)
    {
        var document = await LoadAsync(id, cancellationToken);
        document.Approve(request.DecidedBy, request.Comment, _time.GetUtcNow());
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return document.ToDto();
    }

    public async Task<DocumentDto> RejectAsync(Guid id, DecisionRequest request, CancellationToken cancellationToken)
    {
        var document = await LoadAsync(id, cancellationToken);
        document.Reject(request.DecidedBy, request.Comment, _time.GetUtcNow());
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return document.ToDto();
    }

    public async Task<DownloadResult> DownloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var document = await LoadAsync(id, cancellationToken);
        var stream = await _files.OpenReadAsync(document.StorageKey, cancellationToken);
        return new DownloadResult(stream, document.OriginalFileName, document.ContentType);
    }

    /// <summary>Re-checks the stamp and re-hashes the stored file. Use it to prove nothing changed after approval.</summary>
    public async Task<VerificationDto> VerifyAsync(Guid id, CancellationToken cancellationToken)
    {
        var document = await LoadAsync(id, cancellationToken);

        var intact = false;
        try
        {
            await using var stream = await _files.OpenReadAsync(document.StorageKey, cancellationToken);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
            intact = string.Equals(hash, document.ContentSha256, StringComparison.Ordinal);
        }
        catch (NotFoundException)
        {
            // A missing file is reported as "not intact" rather than as an error.
        }

        var decision = document.Decision;
        return new VerificationDto(
            document.Id,
            document.Status,
            decision is not null,
            decision?.Stamp is { } stamp ? ApprovalStamp.ToDisplayCode(stamp) : null,
            document.IsStampValid(),
            intact);
    }

    private async Task<Document> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        await _documents.FindAsync(id, cancellationToken) ?? throw new NotFoundException("Document", id);

    private async Task<byte[]> ReadLimitedAsync(Stream source, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > _policy.MaxBytes)
            {
                throw new FileTooLargeException(_policy.MaxBytes);
            }

            buffer.Write(chunk, 0, read);
        }

        if (buffer.Length == 0)
        {
            throw new RuleViolationException("The file is empty.");
        }

        return buffer.ToArray();
    }
}
