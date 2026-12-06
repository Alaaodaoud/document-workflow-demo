using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using DocFlow.Api.Infrastructure;
using DocFlow.Application;
using DocFlow.Infrastructure;
using DocFlow.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDocFlowInfrastructure(builder.Configuration, builder.Environment.ContentRootPath);

// Let the web server accept the configured upload size (plus a little for the form fields).
var maxUpload = builder.Configuration.GetValue<long?>("Storage:MaxUploadBytes") ?? DependencyInjection.DefaultMaxUploadBytes;
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxUpload + 1024 * 1024);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = maxUpload + 1024 * 1024);

builder.Services
    .AddControllers(options => options.Filters.Add<DomainExceptionFilter>())
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks().AddDbContextCheck<DocFlowDbContext>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "DocFlow API", Version = "v1" });
    options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml"));
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DocFlowDbContext>();
    await db.Database.MigrateAsync();

    if (app.Configuration.GetValue<bool>("Seed:SampleData"))
    {
        await DevelopmentSeed.RunAsync(db, scope.ServiceProvider.GetRequiredService<IFileStore>(), scope.ServiceProvider.GetRequiredService<TimeProvider>());
    }
}

app.UseExceptionHandler();
app.UseStatusCodePages();

// Downloads are user-supplied files. Tell browsers not to guess a different type for them.
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

// Lets the integration tests start the app with WebApplicationFactory<Program>.
public partial class Program
{
}
