using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocFlow.Application;
using DocFlow.Domain;
using DocFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DocFlow.IntegrationTests;

public abstract class ApiTestBase : IClassFixture<DocFlowApiFactory>
{
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    protected ApiTestBase(DocFlowApiFactory factory)
    {
        Factory = factory;
        Client = factory.CreateClient();
    }

    protected DocFlowApiFactory Factory { get; }
    protected HttpClient Client { get; }

    /// <summary>A tiny but valid-looking PDF. A unique marker makes every file's hash different.</summary>
    protected static byte[] PdfBytes(string marker = "") =>
        Encoding.ASCII.GetBytes($"%PDF-1.4\n% {marker} {Guid.NewGuid():N}\n%%EOF\n");

    protected static string UniqueTitle(string prefix = "Doc") => $"{prefix} {Guid.NewGuid():N}"[..20];

    protected static MultipartFormDataContent UploadForm(
        byte[] content,
        string fileName = "report.pdf",
        string? title = null,
        string category = "Invoice",
        string submittedBy = "Alex Rivera",
        string clientContentType = "application/pdf")
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(clientContentType);
        form.Add(file, "File", fileName);
        if (title is not null)
        {
            form.Add(new StringContent(title), "Title");
        }

        form.Add(new StringContent(category), "Category");
        form.Add(new StringContent(submittedBy), "SubmittedBy");
        return form;
    }

    protected async Task<DocumentDto> UploadAsync(string? title = null, string category = "Invoice", string submittedBy = "Alex Rivera", byte[]? content = null)
    {
        var response = await Client.PostAsync("/api/documents", UploadForm(content ?? PdfBytes(), title: title ?? UniqueTitle(), category: category, submittedBy: submittedBy));
        response.EnsureSuccessStatusCode();
        return await ReadAsync<DocumentDto>(response);
    }

    protected async Task<DocumentDto> UploadInReviewAsync(string reviewer = "Priya Nair")
    {
        var document = await UploadAsync();
        var response = await StartReviewAsync(document.Id, reviewer);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<DocumentDto>(response);
    }

    protected Task<HttpResponseMessage> StartReviewAsync(Guid id, string reviewer) =>
        Client.PostAsJsonAsync($"/api/documents/{id}/start-review", new StartReviewRequest(reviewer));

    protected Task<HttpResponseMessage> ApproveAsync(Guid id, string by, string? comment = null) =>
        Client.PostAsJsonAsync($"/api/documents/{id}/approve", new DecisionRequest(by, comment));

    protected Task<HttpResponseMessage> RejectAsync(Guid id, string by, string? comment) =>
        Client.PostAsJsonAsync($"/api/documents/{id}/reject", new DecisionRequest(by, comment));

    protected async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(Json))!;

    protected Task<DocumentDto> GetAsync(Guid id) => Client.GetFromJsonAsync<DocumentDto>($"/api/documents/{id}", Json)!;

    /// <summary>Runs code directly against the database. Used only to simulate tampering.</summary>
    protected async Task WithDbAsync(Func<DocFlowDbContext, Task> action)
    {
        using var scope = Factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<DocFlowDbContext>());
    }

    protected async Task<string> StorageKeyOfAsync(Guid id)
    {
        var key = "";
        await WithDbAsync(async db => key = (await db.Documents.AsNoTracking().SingleAsync(d => d.Id == id)).StorageKey);
        return key;
    }
}
