using System.Net.Http.Json;
using DocFlow.Application;
using DocFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace DocFlow.IntegrationTests;

public class VerificationTests : ApiTestBase
{
    public VerificationTests(DocFlowApiFactory factory) : base(factory)
    {
    }

    private Task<VerificationDto> VerifyAsync(Guid id) =>
        Client.GetFromJsonAsync<VerificationDto>($"/api/documents/{id}/verify", Json)!;

    private async Task<DocumentDto> ApprovedAsync()
    {
        var document = await UploadInReviewAsync("Priya Nair");
        return await ReadAsync<DocumentDto>(await ApproveAsync(document.Id, "Priya Nair", "OK"));
    }

    [Fact]
    public async Task An_untouched_approved_document_verifies()
    {
        var approved = await ApprovedAsync();

        var result = await VerifyAsync(approved.Id);

        Assert.True(result.HasDecision);
        Assert.True(result.StampValid);
        Assert.True(result.ContentIntact);
        Assert.Equal(approved.StampCode, result.StampCode);
    }

    [Fact]
    public async Task A_document_without_a_decision_has_nothing_to_verify()
    {
        var document = await UploadAsync();

        var result = await VerifyAsync(document.Id);

        Assert.False(result.HasDecision);
        Assert.False(result.StampValid);
        Assert.True(result.ContentIntact);
    }

    [Fact]
    public async Task Changing_who_approved_after_the_fact_breaks_the_stamp()
    {
        var approved = await ApprovedAsync();

        // Simulate someone editing the database row directly.
        await WithDbAsync(async db =>
        {
            var document = await db.Documents.Include(d => d.Events).SingleAsync(d => d.Id == approved.Id);
            var decision = document.Events.Single(e => e.Stamp != null);
            db.Entry(decision).Property(e => e.Actor).CurrentValue = "Mallory Forger";
            await db.SaveChangesAsync();
        });

        var result = await VerifyAsync(approved.Id);

        Assert.False(result.StampValid);
        Assert.True(result.ContentIntact);
    }

    [Fact]
    public async Task Changing_the_stored_file_after_approval_is_detected()
    {
        var approved = await ApprovedAsync();
        var path = Path.Combine(Factory.StoragePath, await StorageKeyOfAsync(approved.Id));

        await File.AppendAllTextAsync(path, "\n% edited after approval\n");

        var result = await VerifyAsync(approved.Id);

        Assert.True(result.StampValid);
        Assert.False(result.ContentIntact);
    }

    [Fact]
    public async Task Changing_the_recorded_file_hash_breaks_the_stamp()
    {
        var approved = await ApprovedAsync();

        await WithDbAsync(async db =>
        {
            var document = await db.Documents.SingleAsync(d => d.Id == approved.Id);
            db.Entry(document).Property(d => d.ContentSha256).CurrentValue = new string('0', 64);
            await db.SaveChangesAsync();
        });

        var result = await VerifyAsync(approved.Id);

        Assert.False(result.StampValid);
        Assert.False(result.ContentIntact);
    }
}
