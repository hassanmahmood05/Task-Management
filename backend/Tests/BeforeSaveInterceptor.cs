using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TaskManagerBackend.Models;

namespace backend.Tests;

/// <summary>
/// Lets a test change the database at an exact point: after an endpoint has loaded and checked
/// a task, and just before its UPDATE/DELETE of that task reaches the database.
/// Keyed by task id, because test methods run in parallel against the same API.
/// Each action runs once, on the first save that modifies or deletes its task.
/// </summary>
public sealed class BeforeSaveInterceptor : SaveChangesInterceptor
{
    private readonly ConcurrentDictionary<long, Func<Task>> _byTaskId = new();

    public void RunOnce(long taskId, Func<Task> action) => _byTaskId[taskId] = action;

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        var writes = eventData.Context!.ChangeTracker.Entries<TaskItem>()
            .Where(e => e.State is EntityState.Modified or EntityState.Deleted)
            .Select(e => e.Entity.Id)
            .ToList();

        foreach (var id in writes)
        {
            if (_byTaskId.TryRemove(id, out var action))
            {
                await action();
            }
        }

        return result;
    }
}
