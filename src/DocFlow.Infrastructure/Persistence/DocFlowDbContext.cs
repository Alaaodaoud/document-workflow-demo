using Microsoft.EntityFrameworkCore;
using DocFlow.Domain;

namespace DocFlow.Infrastructure.Persistence;

public sealed class DocFlowDbContext : DbContext
{
    public DocFlowDbContext(DbContextOptions<DocFlowDbContext> options) : base(options)
    {
    }

    public DbSet<Document> Documents => Set<Document>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
    {
        // SQLite cannot sort a DateTimeOffset column. Storing UTC ticks as an integer keeps the exact value
        // and makes "newest first" a plain integer sort.
        configuration.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
        configuration.Properties<DateTimeOffset?>().HaveConversion<NullableUtcTicksConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Document>(document =>
        {
            document.HasKey(d => d.Id);
            document.Property(d => d.Id).ValueGeneratedNever();
            document.Property(d => d.Title).HasMaxLength(120).IsRequired();
            document.Property(d => d.Category).HasConversion<string>().HasMaxLength(20);
            document.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
            document.Property(d => d.OriginalFileName).HasMaxLength(Document.MaxFileNameLength).IsRequired();
            document.Property(d => d.ContentType).HasMaxLength(60).IsRequired();
            document.Property(d => d.ContentSha256).HasMaxLength(64).IsRequired();
            document.Property(d => d.StorageKey).HasMaxLength(64).IsRequired();
            document.Property(d => d.SubmittedBy).HasMaxLength(80).IsRequired();
            document.Property(d => d.Reviewer).HasMaxLength(80);

            // The UPDATE carries "WHERE Version = @loaded". A second writer on the same version updates zero rows.
            document.Property(d => d.Version).IsConcurrencyToken();

            document.HasIndex(d => d.Status);
            document.HasIndex(d => d.CreatedAt);
            document.HasIndex(d => d.StorageKey).IsUnique();

            document.HasMany(d => d.Events).WithOne().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Cascade);
            document.Navigation(d => d.Events).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        builder.Entity<DocumentEvent>(entry =>
        {
            entry.HasKey(e => e.Id);
            entry.Property(e => e.From).HasConversion<string>().HasMaxLength(20);
            entry.Property(e => e.To).HasConversion<string>().HasMaxLength(20);
            entry.Property(e => e.Actor).HasMaxLength(80).IsRequired();
            entry.Property(e => e.Comment).HasMaxLength(500);
            entry.Property(e => e.Stamp).HasMaxLength(64);
        });
    }
}
