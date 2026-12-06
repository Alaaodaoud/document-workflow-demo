using System.Text;

namespace DocFlow.Domain;

public enum DocumentStatus
{
    Received = 0,
    InReview = 1,
    Approved = 2,
    Rejected = 3
}

public enum DocumentCategory
{
    Invoice = 0,
    Contract = 1,
    PurchaseOrder = 2,
    LeaveRequest = 3,
    Other = 4
}

/// <summary>One entry in a document's audit trail. Decisions (approve/reject) carry an integrity stamp.</summary>
public sealed class DocumentEvent
{
    private DocumentEvent()
    {
    }

    internal DocumentEvent(
        DocumentStatus from,
        DocumentStatus to,
        string actor,
        DateTimeOffset at,
        string? comment,
        string? stamp)
    {
        From = from;
        To = to;
        Actor = actor;
        At = at;
        Comment = comment;
        Stamp = stamp;
    }

    public int Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public DocumentStatus From { get; private set; }
    public DocumentStatus To { get; private set; }
    public string Actor { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public string? Comment { get; private set; }

    /// <summary>Full SHA-256 hex of the decision. Only set on Approved and Rejected events.</summary>
    public string? Stamp { get; private set; }
}

/// <summary>
/// A submitted document and its review workflow:
/// Received → InReview → Approved | Rejected. Approved and Rejected are final.
/// </summary>
public sealed class Document
{
    public const int MaxFileNameLength = 200;

    private readonly List<DocumentEvent> _events = new();

    private Document()
    {
    }

    public Document(
        string title,
        DocumentCategory category,
        string originalFileName,
        string contentType,
        long sizeBytes,
        string contentSha256,
        string storageKey,
        string submittedBy,
        DateTimeOffset now)
    {
        title = Require(title, "Title", 2, 120);
        submittedBy = Require(submittedBy, "Submitter", 2, 80);

        if (!Enum.IsDefined(category))
        {
            throw new RuleViolationException("Unknown category.");
        }

        if (sizeBytes <= 0)
        {
            throw new RuleViolationException("The file is empty.");
        }

        Id = Guid.NewGuid();
        Title = title;
        Category = category;
        OriginalFileName = SanitizeFileName(originalFileName);
        ContentType = contentType;
        SizeBytes = sizeBytes;
        ContentSha256 = contentSha256;
        StorageKey = storageKey;
        SubmittedBy = submittedBy;
        CreatedAt = now;
        UpdatedAt = now;
        Status = DocumentStatus.Received;
        _events.Add(new DocumentEvent(DocumentStatus.Received, DocumentStatus.Received, submittedBy, now, "Document received.", null));
    }

    public Guid Id { get; private set; }
    public string Title { get; private set; } = "";
    public DocumentCategory Category { get; private set; }
    public DocumentStatus Status { get; private set; }

    public string OriginalFileName { get; private set; } = "";
    public string ContentType { get; private set; } = "";
    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 of the file as uploaded. Lets anyone check later that the file was not altered.</summary>
    public string ContentSha256 { get; private set; } = "";

    /// <summary>Opaque server-side name of the stored file. Never derived from user input.</summary>
    public string StorageKey { get; private set; } = "";

    public string SubmittedBy { get; private set; } = "";
    public string? Reviewer { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency token, bumped on every transition.</summary>
    public int Version { get; private set; }

    public IReadOnlyList<DocumentEvent> Events => _events;

    /// <summary>The Approved or Rejected event, once a decision has been made.</summary>
    public DocumentEvent? Decision => _events.LastOrDefault(e => e.Stamp is not null);

    public void StartReview(string reviewer, DateTimeOffset now)
    {
        reviewer = Require(reviewer, "Reviewer", 2, 80);

        if (Status != DocumentStatus.Received)
        {
            throw new InvalidStatusTransitionException(Status, "sent to review");
        }

        // Four-eyes principle: nobody reviews their own submission.
        if (SameName(reviewer, SubmittedBy))
        {
            throw new RuleViolationException("The person who submitted a document cannot review it.");
        }

        Reviewer = reviewer;
        Transition(DocumentStatus.InReview, reviewer, now, "Review started.", stamp: null);
    }

    public void Approve(string decidedBy, string? comment, DateTimeOffset now) =>
        Decide(DocumentStatus.Approved, decidedBy, comment, now);

    public void Reject(string decidedBy, string? comment, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(comment) || comment.Trim().Length < 3)
        {
            throw new RuleViolationException("A reason is required to reject a document.");
        }

        Decide(DocumentStatus.Rejected, decidedBy, comment, now);
    }

    /// <summary>Recomputes the stamp from the stored facts. False if the record was altered after the decision.</summary>
    public bool IsStampValid()
    {
        var decision = Decision;
        if (decision is null)
        {
            return false;
        }

        var expected = ApprovalStamp.Compute(Id, ContentSha256, decision.To, decision.Actor, decision.At);
        return string.Equals(expected, decision.Stamp, StringComparison.Ordinal);
    }

    private void Decide(DocumentStatus decision, string decidedBy, string? comment, DateTimeOffset now)
    {
        decidedBy = Require(decidedBy, "Decision maker", 2, 80);

        if (Status != DocumentStatus.InReview)
        {
            throw new InvalidStatusTransitionException(Status, decision == DocumentStatus.Approved ? "approved" : "rejected");
        }

        if (!SameName(decidedBy, Reviewer!))
        {
            throw new RuleViolationException($"Only the assigned reviewer ({Reviewer}) can decide on this document.");
        }

        var stamp = ApprovalStamp.Compute(Id, ContentSha256, decision, decidedBy, now);
        Transition(decision, decidedBy, now, comment?.Trim(), stamp);
    }

    private void Transition(DocumentStatus to, string actor, DateTimeOffset now, string? comment, string? stamp)
    {
        _events.Add(new DocumentEvent(Status, to, actor, now, comment, stamp));
        Status = to;
        UpdatedAt = now;
        Version++;
    }

    private static bool SameName(string a, string b) =>
        string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Require(string? value, string field, int min, int max)
    {
        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length < min || trimmed.Length > max)
        {
            throw new RuleViolationException($"{field} must be between {min} and {max} characters.");
        }

        return trimmed;
    }

    /// <summary>Keeps only the leaf name, drops control characters, and caps the length.</summary>
    public static string SanitizeFileName(string? name)
    {
        var leaf = (name ?? "").Replace('\\', '/');
        leaf = leaf[(leaf.LastIndexOf('/') + 1)..];

        var cleaned = new StringBuilder();
        foreach (var ch in leaf)
        {
            if (!char.IsControl(ch) && ch != '"' && ch != ';')
            {
                cleaned.Append(ch);
            }
        }

        var result = cleaned.ToString().Trim().TrimStart('.');
        if (result.Length == 0)
        {
            return "document";
        }

        return result.Length > MaxFileNameLength ? result[^MaxFileNameLength..] : result;
    }
}
