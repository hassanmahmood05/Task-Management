using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TaskManagerBackend.Data;

namespace backend.Tests;

/// <summary>
/// Task ids are never reused, so an id always refers to the same task for its whole life.
/// The ownership checks rely on this: a deleted task's id can't come back as someone else's task.
/// </summary>
[TestClass]
public sealed class TaskIdReuseTests
{
    private static TaskApiFactory _factory = null!;
    private static HttpClient _alice = null!;

    [ClassInitialize]
    public static void Init(TestContext _)
    {
        _factory = new TaskApiFactory();
        _alice = _factory.CreateClientAs("alice");
    }

    [ClassCleanup]
    public static void Cleanup()
    {
        _alice.Dispose();
        _factory.Dispose();
    }

    [TestMethod]
    public void Schema_UsesAutoincrementForTaskId()
    {
        using var db = new TaskContext(new DbContextOptionsBuilder<TaskContext>().UseSqlite("Data Source=:memory:").Options);

        var script = db.Database.GenerateCreateScript();

        StringAssert.Contains(script, "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Tasks\" PRIMARY KEY AUTOINCREMENT");
    }

    [TestMethod]
    public async Task DeletingTheNewestTask_DoesNotFreeItsId()
    {
        // Without AUTOINCREMENT, SQLite would give the next task the deleted (highest) id again.
        // Inserted directly, so no other test's tasks can land in between.
        await using var db = _factory.NewContext();
        var newest = new TaskManagerBackend.Models.TaskItem { Title = "Newest", Version = 1, OwnerId = "alice" };
        db.Tasks.Add(newest);
        await db.SaveChangesAsync();
        db.Tasks.Remove(newest);
        await db.SaveChangesAsync();

        var next = new TaskManagerBackend.Models.TaskItem { Title = "Next", Version = 1, OwnerId = "alice" };
        db.Tasks.Add(next);
        await db.SaveChangesAsync();

        Assert.IsTrue(next.Id > newest.Id, $"Id {newest.Id} was reused.");
    }

    [TestMethod]
    public async Task Create_CannotTakeADeletedTasksId()
    {
        var deleted = await CreateTask("Deleted soon");
        (await _alice.DeleteAsync($"/api/tasks/{deleted}/")).EnsureSuccessStatusCode();

        var response = await _alice.PostAsJsonAsync("/api/tasks/", new { id = deleted, title = "Old id please" });

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.IsTrue((await ReadJson(response)).GetProperty("id").GetInt64() > deleted);
        Assert.AreEqual(HttpStatusCode.NotFound, (await _alice.GetAsync($"/api/tasks/{deleted}/")).StatusCode);
    }

    private static async Task<long> CreateTask(string title)
    {
        var response = await _alice.PostAsJsonAsync("/api/tasks/", new { title });
        response.EnsureSuccessStatusCode();
        return (await ReadJson(response)).GetProperty("id").GetInt64();
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
