using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using DocFlow.Application;
using DocFlow.Domain;

namespace DocFlow.Api.Controllers;

public sealed class UploadDocumentForm
{
    /// <summary>The file. Allowed: .pdf, .png, .jpg, .jpeg, .txt. The content is checked, not just the extension.</summary>
    [Required]
    public IFormFile? File { get; set; }

    [Required, StringLength(120, MinimumLength = 2)]
    public string Title { get; set; } = "";

    public DocumentCategory Category { get; set; } = DocumentCategory.Other;

    /// <summary>Name of the person submitting. Version 1 has no sign-in; see the README roadmap.</summary>
    [Required, StringLength(80, MinimumLength = 2)]
    public string SubmittedBy { get; set; } = "";
}

/// <summary>Document intake, review and approval.</summary>
[ApiController]
[Route("api/documents")]
[Produces("application/json")]
public sealed class DocumentsController : ControllerBase
{
    private readonly DocumentService _documents;

    public DocumentsController(DocumentService documents) => _documents = documents;

    /// <summary>Uploads a document. It starts in the Received status.</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(DocumentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<CreatedAtRouteResult> Upload([FromForm] UploadDocumentForm form, CancellationToken cancellationToken)
    {
        await using var content = form.File!.OpenReadStream();
        var created = await _documents.UploadAsync(
            new UploadDocumentCommand(form.Title, form.Category, form.SubmittedBy, form.File.FileName, content),
            cancellationToken);
        return CreatedAtRoute("GetDocument", new { id = created.Id }, created);
    }

    /// <summary>Lists documents, newest first. Filter by status, category or part of the title.</summary>
    [HttpGet]
    public Task<PagedResult<DocumentSummaryDto>> List(
        [FromQuery] DocumentStatus? status,
        [FromQuery] DocumentCategory? category,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        _documents.ListAsync(new DocumentQuery(status, category, search, page, pageSize), cancellationToken);

    /// <summary>Gets one document with its full history.</summary>
    [HttpGet("{id:guid}", Name = "GetDocument")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<DocumentDto> Get(Guid id, CancellationToken cancellationToken) => _documents.GetAsync(id, cancellationToken);

    /// <summary>The audit trail: every status change with who and when. Decisions carry the stamp code.</summary>
    [HttpGet("{id:guid}/history")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<DocumentEventDto>> History(Guid id, CancellationToken cancellationToken) =>
        _documents.GetHistoryAsync(id, cancellationToken);

    /// <summary>Downloads the original file.</summary>
    [HttpGet("{id:guid}/content")]
    [Produces("application/octet-stream")]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(Guid id, CancellationToken cancellationToken)
    {
        var download = await _documents.DownloadAsync(id, cancellationToken);
        return File(download.Content, download.ContentType, download.FileName);
    }

    /// <summary>Received → InReview. Assigns the reviewer. The submitter cannot review their own document.</summary>
    [HttpPost("{id:guid}/start-review")]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<DocumentDto> StartReview(Guid id, StartReviewRequest request, CancellationToken cancellationToken) =>
        _documents.StartReviewAsync(id, request, cancellationToken);

    /// <summary>InReview → Approved. Only the assigned reviewer can approve. Places the electronic stamp.</summary>
    [HttpPost("{id:guid}/approve")]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<DocumentDto> Approve(Guid id, DecisionRequest request, CancellationToken cancellationToken) =>
        _documents.ApproveAsync(id, request, cancellationToken);

    /// <summary>InReview → Rejected. A reason is required. Places the electronic stamp.</summary>
    [HttpPost("{id:guid}/reject")]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<DocumentDto> Reject(Guid id, DecisionRequest request, CancellationToken cancellationToken) =>
        _documents.RejectAsync(id, request, cancellationToken);

    /// <summary>Re-checks the decision stamp and re-hashes the stored file to prove nothing changed after the decision.</summary>
    [HttpGet("{id:guid}/verify")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<VerificationDto> Verify(Guid id, CancellationToken cancellationToken) =>
        _documents.VerifyAsync(id, cancellationToken);
}
