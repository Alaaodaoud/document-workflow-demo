using DocFlow.Domain;

namespace DocFlow.Application;

// The Application layer owns these interfaces. Infrastructure implements them,
// so the workflow logic never depends on EF Core or on the file system.

public sealed record DocumentQuery(
    DocumentStatus? Status = null,
    DocumentCategory? Category = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 20);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public interface IDocumentRepository
{
    Task<Document?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<(IReadOnlyList<Document> Items, int Total)> QueryAsync(DocumentQuery query, CancellationToken cancellationToken);
    void Add(Document document);
}

public interface IFileStore
{
    Task SaveAsync(string key, Stream content, CancellationToken cancellationToken);

    /// <summary>Opens a stored file. Throws <see cref="NotFoundException"/> if it is missing.</summary>
    Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

public interface IUnitOfWork
{
    /// <summary>Saves in one transaction. Throws <see cref="ConcurrencyConflictException"/> when another writer got there first.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record UploadPolicy(long MaxBytes);
