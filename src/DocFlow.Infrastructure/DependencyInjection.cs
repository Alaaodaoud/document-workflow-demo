using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using DocFlow.Application;
using DocFlow.Infrastructure.Persistence;
using DocFlow.Infrastructure.Storage;

namespace DocFlow.Infrastructure;

public static class DependencyInjection
{
    public const long DefaultMaxUploadBytes = 10 * 1024 * 1024;

    /// <param name="contentRoot">Relative paths in the configuration are resolved against this folder, so results do not depend on the working directory.</param>
    public static IServiceCollection AddDocFlowInfrastructure(this IServiceCollection services, IConfiguration configuration, string contentRoot)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
        var builder = new SqliteConnectionStringBuilder(connectionString);
        if (!Path.IsPathRooted(builder.DataSource) && builder.DataSource != ":memory:")
        {
            builder.DataSource = Path.Combine(contentRoot, builder.DataSource);
        }

        if (builder.DataSource != ":memory:" && Path.GetDirectoryName(builder.DataSource) is { Length: > 0 } databaseFolder)
        {
            Directory.CreateDirectory(databaseFolder);
        }

        var storagePath = configuration["Storage:RootPath"] ?? "App_Data/files";
        if (!Path.IsPathRooted(storagePath))
        {
            storagePath = Path.Combine(contentRoot, storagePath);
        }

        var maxBytes = long.TryParse(configuration["Storage:MaxUploadBytes"], out var configured) ? configured : DefaultMaxUploadBytes;

        services.AddDbContext<DocFlowDbContext>(options => options.UseSqlite(builder.ToString()));
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddSingleton<IFileStore>(_ => new LocalFileStore(storagePath));
        services.AddSingleton(new UploadPolicy(maxBytes));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<DocumentService>();
        return services;
    }
}
