using System.Net;
using System.Security.Cryptography;
using DocFlow.Domain;
using Microsoft.AspNetCore.Mvc;

namespace DocFlow.IntegrationTests;

public class UploadAndDownloadTests : ApiTestBase
{
    public UploadAndDownloadTests(DocFlowApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Health_endpoint_reports_healthy()
    {
        var response = await Client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Upload_returns_201_and_a_received_document_with_the_file_hash()
    {
        var bytes = PdfBytes("hash-check");

        var response = await Client.PostAsync("/api/documents", UploadForm(bytes, title: "Invoice 42", submittedBy: "Alex Rivera"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var document = await ReadAsync<DocFlow.Application.DocumentDto>(response);
        Assert.Equal(DocumentStatus.Received, document.Status);
        Assert.Equal("application/pdf", document.ContentType);
        Assert.Equal(bytes.Length, document.SizeBytes);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), document.ContentSha256);
        Assert.Null(document.StampCode);
        Assert.Single(document.History);
    }

    [Fact]
    public async Task Download_returns_exactly_the_uploaded_bytes_with_safe_headers()
    {
        var bytes = PdfBytes("download");
        var created = await ReadAsync<DocFlow.Application.DocumentDto>(
            await Client.PostAsync("/api/documents", UploadForm(bytes, fileName: "quarterly report.pdf", title: UniqueTitle())));

        var response = await Client.GetAsync($"/api/documents/{created.Id}/content");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Contains("quarterly report.pdf", response.Content.Headers.ContentDisposition.FileNameStar ?? response.Content.Headers.ContentDisposition.FileName);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Path_tricks_in_the_file_name_are_reduced_to_a_leaf_name()
    {
        var response = await Client.PostAsync("/api/documents", UploadForm(PdfBytes(), fileName: "../../etc/passwd.pdf", title: UniqueTitle()));

        var document = await ReadAsync<DocFlow.Application.DocumentDto>(response);
        Assert.Equal("passwd.pdf", document.OriginalFileName);
        // Stored files are named by random key only.
        Assert.All(Directory.GetFiles(Factory.StoragePath), path => Assert.Matches("^[0-9a-f]{32}$", Path.GetFileName(path)));
    }

    [Fact]
    public async Task The_client_content_type_is_ignored()
    {
        var response = await Client.PostAsync("/api/documents", UploadForm(PdfBytes(), title: UniqueTitle(), clientContentType: "text/html"));

        var document = await ReadAsync<DocFlow.Application.DocumentDto>(response);
        Assert.Equal("application/pdf", document.ContentType);
    }

    [Fact]
    public async Task An_executable_renamed_to_pdf_is_a_415()
    {
        var fake = System.Text.Encoding.ASCII.GetBytes("MZ\u0090\u0000\u0003 this is not a pdf");

        var response = await Client.PostAsync("/api/documents", UploadForm(fake, fileName: "invoice.pdf", title: UniqueTitle()));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("Unsupported file type", (await ReadAsync<ProblemDetails>(response)).Title);
    }

    [Fact]
    public async Task A_disallowed_extension_is_a_415()
    {
        var response = await Client.PostAsync("/api/documents", UploadForm(PdfBytes(), fileName: "run.exe", title: UniqueTitle()));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task A_file_over_the_limit_is_a_413_and_nothing_is_stored()
    {
        var before = Directory.Exists(Factory.StoragePath) ? Directory.GetFiles(Factory.StoragePath).Length : 0;
        var big = new byte[(int)DocFlowApiFactory.MaxUploadBytes + 1];
        "%PDF-1.4"u8.CopyTo(big);

        var response = await Client.PostAsync("/api/documents", UploadForm(big, title: UniqueTitle()));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        var after = Directory.Exists(Factory.StoragePath) ? Directory.GetFiles(Factory.StoragePath).Length : 0;
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task An_empty_file_is_rejected()
    {
        var response = await Client.PostAsync("/api/documents", UploadForm(Array.Empty<byte>(), title: UniqueTitle()));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Missing_title_is_a_400_validation_problem()
    {
        var response = await Client.PostAsync("/api/documents", UploadForm(PdfBytes(), title: null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Title", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Missing_file_is_a_400()
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent("No file here"), "Title" },
            { new StringContent("Alex Rivera"), "SubmittedBy" }
        };

        var response = await Client.PostAsync("/api/documents", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_document_is_a_404_problem_for_every_read_endpoint()
    {
        var id = Guid.NewGuid();

        foreach (var path in new[] { "", "/history", "/content", "/verify" })
        {
            var response = await Client.GetAsync($"/api/documents/{id}{path}");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("Not found", (await ReadAsync<ProblemDetails>(response)).Title);
        }
    }

    [Fact]
    public async Task Download_of_a_missing_stored_file_is_a_404_not_a_500()
    {
        var created = await UploadAsync();
        File.Delete(Path.Combine(Factory.StoragePath, await StorageKeyOfAsync(created.Id)));

        var response = await Client.GetAsync($"/api/documents/{created.Id}/content");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
