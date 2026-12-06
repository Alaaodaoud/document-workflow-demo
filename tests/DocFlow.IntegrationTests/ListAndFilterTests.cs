using System.Net.Http.Json;
using DocFlow.Application;
using DocFlow.Domain;

namespace DocFlow.IntegrationTests;

public class ListAndFilterTests : ApiTestBase
{
    public ListAndFilterTests(DocFlowApiFactory factory) : base(factory)
    {
    }

    private Task<PagedResult<DocumentSummaryDto>> ListAsync(string query) =>
        Client.GetFromJsonAsync<PagedResult<DocumentSummaryDto>>($"/api/documents{query}", Json)!;

    [Fact]
    public async Task Filters_by_status()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var received = await UploadAsync(title: $"Received {tag}");
        var inReview = await UploadAsync(title: $"Review {tag}");
        await StartReviewAsync(inReview.Id, "Priya Nair");

        var result = await ListAsync($"?status=InReview&search={tag}");

        Assert.Single(result.Items);
        Assert.Equal(inReview.Id, result.Items[0].Id);
        Assert.DoesNotContain(result.Items, i => i.Id == received.Id);
    }

    [Fact]
    public async Task Filters_by_category_and_combines_filters()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        await UploadAsync(title: $"Invoice {tag}", category: "Invoice");
        var contract = await UploadAsync(title: $"Contract {tag}", category: "Contract");

        var byCategory = await ListAsync($"?category=Contract&search={tag}");
        var mismatch = await ListAsync($"?category=Contract&status=Approved&search={tag}");

        Assert.Equal(contract.Id, Assert.Single(byCategory.Items).Id);
        Assert.Empty(mismatch.Items);
        Assert.Equal(0, mismatch.Total);
    }

    [Fact]
    public async Task Search_ignores_case_and_treats_wildcards_literally()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var exact = await UploadAsync(title: $"Budget 100% {tag}");
        await UploadAsync(title: $"Budget 1000 {tag}");

        var caseInsensitive = await ListAsync($"?search=BUDGET%20100%25%20{tag.ToUpperInvariant()}");
        var percentOnly = await ListAsync($"?search=100%25%20{tag}");
        var underscore = await ListAsync($"?search=Budget_100%20{tag}");

        Assert.Equal(exact.Id, Assert.Single(caseInsensitive.Items).Id);
        Assert.Equal(exact.Id, Assert.Single(percentOnly.Items).Id);
        Assert.Empty(underscore.Items);
    }

    [Fact]
    public async Task Newest_first_with_paging()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var first = await UploadAsync(title: $"Page A {tag}");
        await Task.Delay(5);
        var second = await UploadAsync(title: $"Page B {tag}");
        await Task.Delay(5);
        var third = await UploadAsync(title: $"Page C {tag}");

        var page1 = await ListAsync($"?search={tag}&pageSize=2&page=1");
        var page2 = await ListAsync($"?search={tag}&pageSize=2&page=2");

        Assert.Equal(3, page1.Total);
        Assert.Equal(new[] { third.Id, second.Id }, page1.Items.Select(i => i.Id));
        Assert.Equal(new[] { first.Id }, page2.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task Page_size_is_capped_and_bad_paging_values_are_corrected()
    {
        var result = await ListAsync("?pageSize=100000&page=-4");

        Assert.Equal(100, result.PageSize);
        Assert.Equal(1, result.Page);
    }

    [Fact]
    public async Task Invalid_filter_value_is_a_400()
    {
        var response = await Client.GetAsync("/api/documents?status=Banana");

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }
}
