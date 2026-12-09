using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace backend.Tests;

[TestClass]
public sealed class TaskDueDateApiTests
{
    private static TaskApiFactory _factory = null!;
    private static HttpClient _client = null!;

    [ClassInitialize]
    public static void Init(TestContext _)
    {
        _factory = new TaskApiFactory();
        _client = _factory.CreateClientAs("test-user");
    }

    [ClassCleanup]
    public static void Cleanup()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [TestMethod]
    public async Task DueDate_ReadBackFromDatabase_IsMarkedAsUtc()
    {
        var due = DateTime.UtcNow.AddDays(2);
        var created = await _client.PostAsJsonAsync("/api/tasks/", new { title = "Due soon", dueDate = due });
        var id = (await ReadJson(created)).GetProperty("id").GetInt64();

        // GET reads from SQLite, which is where the time zone used to be lost.
        var text = (await ReadJson(await _client.GetAsync($"/api/tasks/{id}/"))).GetProperty("dueDate").GetString()!;

        Assert.IsTrue(text.EndsWith('Z'), $"Expected a UTC timestamp ending in Z, got {text}");
        var readBack = DateTimeOffset.Parse(text).UtcDateTime;
        Assert.IsTrue((readBack - due).Duration() < TimeSpan.FromMilliseconds(1), $"Sent {due:o}, got {readBack:o}");
    }

    [TestMethod]
    public async Task DueDate_SentWithOffset_IsStoredAsTheSameInstant()
    {
        // 10:00 in UTC+05:00 is 05:00 UTC.
        var due = DateTimeOffset.UtcNow.AddDays(3).Date.AddHours(10);
        var sent = new DateTimeOffset(due, TimeSpan.FromHours(5));

        var created = await _client.PostAsJsonAsync("/api/tasks/", new { title = "Offset", dueDate = sent });
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        var id = (await ReadJson(created)).GetProperty("id").GetInt64();

        var text = (await ReadJson(await _client.GetAsync($"/api/tasks/{id}/"))).GetProperty("dueDate").GetString()!;

        Assert.AreEqual(sent.UtcDateTime, DateTimeOffset.Parse(text).UtcDateTime);
    }

    [TestMethod]
    public async Task ListEndpoint_ReturnsUtcDueDates()
    {
        await _client.PostAsJsonAsync("/api/tasks/", new { title = "In list", dueDate = DateTime.UtcNow.AddDays(1) });

        var list = await ReadJson(await _client.GetAsync("/api/tasks/"));

        foreach (var task in list.EnumerateArray())
        {
            var due = task.GetProperty("dueDate");
            if (due.ValueKind == JsonValueKind.String)
            {
                Assert.IsTrue(due.GetString()!.EndsWith('Z'), $"Task {task.GetProperty("id")} due date is not UTC: {due}");
            }
        }
    }

    [TestMethod]
    public async Task OverdueTask_CanBeEditedWhenDueDateIsUnchanged()
    {
        var (id, dueDate) = await CreateOverdueTask("Overdue");

        // Same (past) due date as stored; only the title and status change.
        var response = await Put(id, title: "Typo fixed", status: "IN_PROGRESS", dueDate: dueDate);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("Typo fixed", (await ReadJson(response)).GetProperty("title").GetString());
    }

    [TestMethod]
    public async Task OverdueTask_MovingToAnotherPastDate_Returns400()
    {
        var (id, dueDate) = await CreateOverdueTask("Still overdue");

        var response = await Put(id, title: "Still overdue", status: "TODO", dueDate: dueDate.AddDays(-1));

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [TestMethod]
    public async Task OverdueTask_MovingToAFutureDate_Succeeds()
    {
        var (id, _) = await CreateOverdueTask("Rescheduled");

        var response = await Put(id, title: "Rescheduled", status: "TODO", dueDate: DateTime.UtcNow.AddDays(1));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task Create_WithPastDueDate_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/api/tasks/", new { title = "Born late", dueDate = DateTime.UtcNow.AddHours(-1) });

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // The API never accepts a past due date for a new task, so an overdue one is made the way it
    // happens for real: created with a date a moment ahead, which then passes.
    private static async Task<(long Id, DateTime DueDate)> CreateOverdueTask(string title)
    {
        var dueDate = DateTime.UtcNow.AddSeconds(2);
        var created = await _client.PostAsJsonAsync("/api/tasks/", new { title, dueDate });
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        var body = await ReadJson(created);

        await Task.Delay(TimeSpan.FromSeconds(2.5));

        var stored = DateTimeOffset.Parse(body.GetProperty("dueDate").GetString()!).UtcDateTime;
        return (body.GetProperty("id").GetInt64(), stored);
    }

    private static async Task<HttpResponseMessage> Put(long id, string title, string status, DateTime dueDate)
    {
        var current = await ReadJson(await _client.GetAsync($"/api/tasks/{id}/"));
        var version = current.GetProperty("version").GetInt32();
        return await _client.PutAsJsonAsync($"/api/tasks/{id}/", new { title, status, dueDate, version });
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
