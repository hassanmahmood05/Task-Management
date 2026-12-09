using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TaskManagerBackend.Models;
using TaskStatus = TaskManagerBackend.Models.TaskStatus;

namespace backend.Tests;

/// <summary>
/// The ownership check and the write must refer to the same task. Here the checked task is
/// deleted and replaced by another user's task with the same id and version after the check
/// but before the save. The write must miss the replacement, and the response must not
/// treat the replacement as the caller's task.
/// </summary>
[TestClass]
public sealed class TaskOwnershipRaceApiTests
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
    public async Task Update_WhenTaskIsReplacedByAnotherUsersTask_DoesNotChangeIt()
    {
        var id = await CreateTask("Alice's task");
        ReplaceBeforeNextSave(id);

        var response = await _alice.PutAsJsonAsync($"/api/tasks/{id}/",
            new { title = "Alice's edit", status = "TODO", version = 1 });

        // Ownership is checked again on the reloaded row: no 409 carrying Bob's task as "current".
        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await ReadJson(response);
        Assert.AreEqual("NOT_TASK_OWNER", body.GetProperty("code").GetString());
        Assert.IsFalse(body.TryGetProperty("current", out _));
        await AssertReplacementUntouched(id);
    }

    [TestMethod]
    public async Task Delete_WhenTaskIsReplacedByAnotherUsersTask_DoesNotDeleteIt()
    {
        var id = await CreateTask("Alice's task");
        ReplaceBeforeNextSave(id);

        var response = await _alice.DeleteAsync($"/api/tasks/{id}/");

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertReplacementUntouched(id);
    }

    [TestMethod]
    public async Task BulkStatus_WhenTaskIsReplacedByAnotherUsersTask_DoesNotChangeIt()
    {
        var id = await CreateTask("Alice's task");
        ReplaceBeforeNextSave(id);

        var response = await _alice.PatchAsJsonAsync("/api/tasks/bulk-status",
            new { status = "IN_PROGRESS", items = new[] { new { id, version = 1 } } });

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        await AssertReplacementUntouched(id);
    }

    [TestMethod]
    public async Task Update_WhenOwnTaskWasEditedMeanwhile_StillReturnsVersionConflict()
    {
        var id = await CreateTask("Alice's task");
        _factory.BeforeSave.RunOnce(id, async () =>
        {
            await using var db = _factory.NewContext();
            var task = await db.Tasks.SingleAsync(t => t.Id == id);
            task.Title = "Alice's other tab";
            task.Version++;
            await db.SaveChangesAsync();
        });

        var response = await _alice.PutAsJsonAsync($"/api/tasks/{id}/",
            new { title = "Alice's edit", status = "TODO", version = 1 });

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        var current = (await ReadJson(response)).GetProperty("current");
        Assert.AreEqual("Alice's other tab", current.GetProperty("title").GetString());
    }

    [TestMethod]
    public async Task Create_IgnoresClientId()
    {
        var existing = await CreateTask("Already here");

        var response = await _alice.PostAsJsonAsync("/api/tasks/", new { id = existing, title = "Same id please" });

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreNotEqual(existing, (await ReadJson(response)).GetProperty("id").GetInt64());
    }

    /// <summary>After the API's checks pass, swap the task for Bob's task with the same id and version.</summary>
    private static void ReplaceBeforeNextSave(long id) =>
        _factory.BeforeSave.RunOnce(id, async () =>
        {
            await using var db = _factory.NewContext();
            db.Tasks.Remove(await db.Tasks.SingleAsync(t => t.Id == id));
            await db.SaveChangesAsync();

            db.Tasks.Add(new TaskItem
            {
                Id = id,
                Title = "Bob's replacement",
                Status = TaskStatus.TODO,
                Version = 1,
                OwnerId = "bob"
            });
            await db.SaveChangesAsync();
        });

    private static async Task AssertReplacementUntouched(long id)
    {
        await using var db = _factory.NewContext();
        var stored = await db.Tasks.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id);
        Assert.IsNotNull(stored, "Bob's task was deleted.");
        Assert.AreEqual("bob", stored.OwnerId);
        Assert.AreEqual("Bob's replacement", stored.Title);
        Assert.AreEqual(TaskStatus.TODO, stored.Status);
        Assert.AreEqual(1, stored.Version);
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
