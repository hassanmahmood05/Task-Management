using Microsoft.EntityFrameworkCore;
using TaskManagerBackend.Models;

namespace TaskManagerBackend.Data;

public class TaskContext : DbContext
{
    public TaskContext(DbContextOptions<TaskContext> options) : base(options) { }

    public DbSet<TaskItem> Tasks => Set<TaskItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Task ids are never reused: SQLite AUTOINCREMENT keeps the highest id ever issued, so
        // deleting the newest task doesn't free its id. An id always means the same task, which the
        // ownership checks rely on. (EF already does this by convention; stated here so it can't
        // silently go away. Clients can't pick ids either: POST ignores any id in the body.)
        modelBuilder.Entity<TaskItem>()
            .Property(t => t.Id)
            .UseAutoincrement();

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

        // Binds the ownership check to the write. An endpoint checks the owner of the row it loaded;
        // EF then adds "AND OwnerId = <that owner>" to the UPDATE/DELETE. Ids are never reused (see
        // above), so this is a second line of defence: should a row ever be replaced by another
        // user's task in between, no row matches and SaveChanges throws DbUpdateConcurrencyException
        // instead of changing their task.
        modelBuilder.Entity<TaskItem>()
            .Property(t => t.OwnerId)
            .IsConcurrencyToken();

        modelBuilder.Entity<TaskItem>()
            .HasIndex(t => t.OwnerId);
    }
}
