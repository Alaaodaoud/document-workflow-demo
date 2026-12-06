using System.Net;
using System.Net.Http.Json;
using DocFlow.Application;
using DocFlow.Domain;
using Microsoft.AspNetCore.Mvc;

namespace DocFlow.IntegrationTests;

public class WorkflowTests : ApiTestBase
{
    public WorkflowTests(DocFlowApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Full_approval_path_records_who_and_when_and_places_a_stamp()
    {
        var created = await UploadAsync(submittedBy: "Alex Rivera");

        var started = await ReadAsync<DocumentDto>(await StartReviewAsync(created.Id, "Priya Nair"));
        Assert.Equal(DocumentStatus.InReview, started.Status);
        Assert.Equal("Priya Nair", started.Reviewer);
        Assert.Null(started.StampCode);

        var approved = await ReadAsync<DocumentDto>(await ApproveAsync(created.Id, "Priya Nair", "Amounts match."));

        Assert.Equal(DocumentStatus.Approved, approved.Status);
        Assert.Matches("^[0-9A-F]{4}(-[0-9A-F]{4}){3}$", approved.StampCode);
        Assert.Equal(3, approved.History.Count);
        var decision = approved.History[^1];
        Assert.Equal("Priya Nair", decision.Actor);
        Assert.Equal("Amounts match.", decision.Comment);
        Assert.Equal(approved.StampCode, decision.StampCode);
        Assert.True(decision.At >= approved.CreatedAt);
    }

    [Fact]
    public async Task Rejection_needs_a_reason_and_is_then_stamped()
    {
        var document = await UploadInReviewAsync();

        var noReason = await RejectAsync(document.Id, "Priya Nair", "  ");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noReason.StatusCode);
        Assert.Equal(DocumentStatus.InReview, (await GetAsync(document.Id)).Status);

        var rejected = await ReadAsync<DocumentDto>(await RejectAsync(document.Id, "Priya Nair", "Missing signature page."));
        Assert.Equal(DocumentStatus.Rejected, rejected.Status);
        Assert.NotNull(rejected.StampCode);
    }

    [Fact]
    public async Task Submitter_cannot_send_their_own_document_to_review()
    {
        var document = await UploadAsync(submittedBy: "Alex Rivera");

        var response = await StartReviewAsync(document.Id, "alex rivera");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(DocumentStatus.Received, (await GetAsync(document.Id)).Status);
    }

    [Fact]
    public async Task Only_the_assigned_reviewer_can_decide()
    {
        var document = await UploadInReviewAsync("Priya Nair");

        var other = await ApproveAsync(document.Id, "Someone Else");
        var submitter = await ApproveAsync(document.Id, "Alex Rivera");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, other.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, submitter.StatusCode);
        Assert.Equal(DocumentStatus.InReview, (await GetAsync(document.Id)).Status);
    }

    [Fact]
    public async Task Deciding_before_review_starts_is_a_409()
    {
        var document = await UploadAsync();

        var response = await ApproveAsync(document.Id, "Priya Nair");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Conflict", (await ReadAsync<ProblemDetails>(response)).Title);
    }

    [Fact]
    public async Task A_decision_is_final()
    {
        var document = await UploadInReviewAsync();
        await ApproveAsync(document.Id, "Priya Nair");

        var again = await ApproveAsync(document.Id, "Priya Nair");
        var flip = await RejectAsync(document.Id, "Priya Nair", "Changed my mind");

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, flip.StatusCode);
        Assert.Equal(DocumentStatus.Approved, (await GetAsync(document.Id)).Status);
    }

    [Fact]
    public async Task Review_cannot_be_started_twice()
    {
        var document = await UploadInReviewAsync("Priya Nair");

        var response = await StartReviewAsync(document.Id, "Another Person");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Priya Nair", (await GetAsync(document.Id)).Reviewer);
    }

    [Fact]
    public async Task Blank_names_are_a_400()
    {
        var document = await UploadAsync();

        var response = await StartReviewAsync(document.Id, "");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task History_lists_every_step_in_order()
    {
        var document = await UploadInReviewAsync("Priya Nair");
        await ApproveAsync(document.Id, "Priya Nair", "OK");

        var history = await Client.GetFromJsonAsync<List<DocumentEventDto>>($"/api/documents/{document.Id}/history", Json);

        Assert.Equal(
            new[] { DocumentStatus.Received, DocumentStatus.InReview, DocumentStatus.Approved },
            history!.Select(e => e.To));
        Assert.Equal(new[] { "Alex Rivera", "Priya Nair", "Priya Nair" }, history!.Select(e => e.Actor));
        Assert.Equal(history!.OrderBy(e => e.At).Select(e => e.To), history!.Select(e => e.To));
    }

    [Fact]
    public async Task Two_decisions_racing_cannot_both_win()
    {
        var document = await UploadInReviewAsync("Priya Nair");

        var responses = await Task.WhenAll(
            ApproveAsync(document.Id, "Priya Nair"),
            RejectAsync(document.Id, "Priya Nair", "Rejecting at the same moment"));

        // Whichever loses sees either "already decided" or a lost optimistic-concurrency race. Both are 409.
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        var final = await GetAsync(document.Id);
        Assert.Contains(final.Status, new[] { DocumentStatus.Approved, DocumentStatus.Rejected });
        Assert.Equal(1, final.History.Count(e => e.StampCode is not null));
    }
}
