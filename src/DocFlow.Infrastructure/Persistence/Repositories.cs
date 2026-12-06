using Microsoft.EntityFrameworkCore;
using DocFlow.Application;
using DocFlow.Domain;

namespace DocFlow.Infrastructure.Persistence;

internal sealed class DocumentRepository : IDocumentRepository
{
    private readonly DocFlowDbContext _db;

    public DocumentRepository(DocFlowDbContext db) => _db = db;

    public Task<Document?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Documents.Include(d => d.Events).FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<(IReadOnlyList<Document> Items, int Total)> QueryAsync(DocumentQuery query, CancellationToken cancellationToken)
    {
        var documents = _db.Documents.AsNoTracking().AsQueryable();

        if (query.Status is { } status)
        {
            documents = documents.Where(d => d.Status == status);
        }

        if (query.Category is { } category)
        {
            documents = documents.Where(d => d.Category == category);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            // LIKE with the wildcard characters in the user's text escaped, so "100%" searches for "100%".
            var escaped = query.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            documents = documents.Where(d => EF.Functions.Like(d.Title, $"%{escaped}%", "\\"));
        }

        var total = await documents.CountAsync(cancellationToken);
        var items = await documents
            .OrderByDescending(d => d.CreatedAt)
            .ThenBy(d => d.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public void Add(Document document) => _db.Documents.Add(document);
}

internal sealed class EfUnitOfWork : IUnitOfWork
{
    private readonly DocFlowDbContext _db;

    public EfUnitOfWork(DocFlowDbContext db) => _db = db;

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException();
        }
    }
}
