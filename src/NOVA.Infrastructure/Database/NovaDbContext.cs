using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Nova.Core.Models;

namespace Nova.Infrastructure.Database;

public sealed class NovaDbContext(DbContextOptions<NovaDbContext> options) : DbContext(options)
{
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<ProviderRecord> Providers => Set<ProviderRecord>();
    public DbSet<ModelRecord> Models => Set<ModelRecord>();
    public DbSet<MemoryEntry> Memories => Set<MemoryEntry>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentChunk> DocumentChunks => Set<DocumentChunk>();
    public DbSet<ToolExecution> ToolExecutions => Set<ToolExecution>();
    public DbSet<PrivacyEvent> PrivacyEvents => Set<PrivacyEvent>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // SQLite cannot ORDER BY DateTimeOffset. Unix milliseconds sort correctly
        // and keep the domain model expressive.
        builder.Properties<DateTimeOffset>()
            .HaveConversion<DateTimeOffsetToUnixMilliseconds>();

        builder.Properties<DateTimeOffset?>()
            .HaveConversion<NullableDateTimeOffsetToUnixMilliseconds>();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Conversation>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UpdatedAt);
        });

        b.Entity<Message>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.HasIndex(x => x.ConversationId);
            e.HasOne<Conversation>()
                .WithMany()
                .HasForeignKey(x => x.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ProviderRecord>().HasKey(x => x.Id);
        b.Entity<ModelRecord>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.ProviderId);
        });

        b.Entity<MemoryEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Enabled);
        });

        b.Entity<Document>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.ContentHash);
        });

        b.Entity<DocumentChunk>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.HasIndex(x => x.DocumentId);
            e.HasOne<Document>()
                .WithMany()
                .HasForeignKey(x => x.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ToolExecution>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.HasIndex(x => x.ToolName);
        });

        b.Entity<PrivacyEvent>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.HasIndex(x => x.Timestamp);
        });
    }
}

public sealed class DateTimeOffsetToUnixMilliseconds()
    : ValueConverter<DateTimeOffset, long>(
        value => value.ToUnixTimeMilliseconds(),
        value => DateTimeOffset.FromUnixTimeMilliseconds(value));

public sealed class NullableDateTimeOffsetToUnixMilliseconds()
    : ValueConverter<DateTimeOffset?, long?>(
        value => value == null ? null : value.Value.ToUnixTimeMilliseconds(),
        value => value == null ? null : DateTimeOffset.FromUnixTimeMilliseconds(value.Value));
