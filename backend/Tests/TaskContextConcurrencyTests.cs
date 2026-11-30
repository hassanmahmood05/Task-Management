using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TaskManagerBackend.Data;
using TaskManagerBackend.Models;

namespace backend.Tests;

/// <summary>
/// Data-layer test for the race the API's read-then-compare check cannot catch on its own:
/// two saves based on the same version, where only the first may win.
/// </summary>
[TestClass]
public sealed class TaskContextConcurrencyTests
{
    private string _dbPath = null!;

    [TestInitialize]
    public void Init() =>
        _dbPath = Path.Combine(Path.GetTempPath(), $"taskctx-tests-{Guid.NewGuid():N}.db");

    [TestCleanup]
    public void Cleanup()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _dbPath, $"{_dbPath}-shm", $"{_dbPath}-wal" })
        {
            File.Delete(file);
        }
    }

    [TestMethod]
    public void ConcurrentSaves_SecondWriterGetsConcurrencyException()
    {
        long id;
        using (var setup = NewContext())
        {
            setup.Database.EnsureCreated();
            var task = new TaskItem { Title = "Race", Version = 1 };
            setup.Tasks.Add(task);
            setup.SaveChanges();
            id = task.Id;
        }

        // Both contexts load version 1 before either saves.
        using var first = NewContext();
        using var second = NewContext();
        var firstCopy = first.Tasks.Single(t => t.Id == id);
        var secondCopy = second.Tasks.Single(t => t.Id == id);

        // Each writer updates like the PUT endpoint does: change fields, add 1 to Version.
        firstCopy.Title = "First writer";
        firstCopy.Version++;
        first.SaveChanges();

        secondCopy.Title = "Second writer";
        secondCopy.Version++;
        Assert.ThrowsExactly<DbUpdateConcurrencyException>(() => second.SaveChanges());

        using var check = NewContext();
        var stored = check.Tasks.Single(t => t.Id == id);
        Assert.AreEqual("First writer", stored.Title);
        Assert.AreEqual(2, stored.Version);
    }

    private TaskContext NewContext() =>
        new(new DbContextOptionsBuilder<TaskContext>().UseSqlite($"Data Source={_dbPath}").Options);
}
