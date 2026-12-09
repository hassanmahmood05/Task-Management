using Microsoft.EntityFrameworkCore;
using TaskManagerBackend.Models;

namespace TaskManagerBackend.Data;

public class TaskContext : DbContext
{
    public TaskContext(DbContextOptions<TaskContext> options) : base(options) { }

    public DbSet<TaskItem> Tasks => Set<TaskItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // store enum as string (so JSON / DB values are "TODO", "IN_PROGRESS", "DONE")
        modelBuilder.Entity<TaskItem>()
            .Property(t => t.Status)
            .HasConversion<string>();

        // Due dates are saved in UTC, but SQLite stores them as plain text without a time zone,
        // so they come back as "unspecified" and the JSON has no "Z". Mark them as UTC when read.
        modelBuilder.Entity<TaskItem>()
            .Property(t => t.DueDate)
            .HasConversion(
                v => v,
                v => v == null ? v : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc));

        // EF adds "WHERE Version = <value when loaded>" to every UPDATE, so if someone else
        // saved in between, no row matches and SaveChanges throws DbUpdateConcurrencyException.
        modelBuilder.Entity<TaskItem>()
            .Property(t => t.Version)
            .IsConcurrencyToken();

        modelBuilder.Entity<TaskItem>()
            .HasIndex(t => t.OwnerId);
    }
}
