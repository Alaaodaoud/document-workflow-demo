using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DocFlow.IntegrationTests;

/// <summary>
/// Starts the real application (real pipeline, real EF Core, real migrations, real file store)
/// on a throwaway SQLite file and a throwaway folder. A file database is used instead of :memory:
/// so the concurrency tests can send requests in parallel.
/// </summary>
public sealed class DocFlowApiFactory : WebApplicationFactory<Program>
{
    public const long MaxUploadBytes = 64 * 1024;

    private readonly string _workFolder = Path.Combine(Path.GetTempPath(), $"docflow-test-{Guid.NewGuid():N}");

    public string StoragePath => Path.Combine(_workFolder, "files");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_workFolder);
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={Path.Combine(_workFolder, "test.db")}");
        builder.UseSetting("Storage:RootPath", StoragePath);
        builder.UseSetting("Storage:MaxUploadBytes", MaxUploadBytes.ToString());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_workFolder, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: a temp folder left behind is harmless.
        }
    }
}
