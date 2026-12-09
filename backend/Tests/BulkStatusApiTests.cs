using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace backend.Tests;

[TestClass]
public sealed class BulkStatusApiTests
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
    public async Task AllValid_UpdatesEveryTaskAndBumpsVersions()
    {
        var a = await CreateTask("A");
        var b = await CreateTask("B");

        var response = await BulkStatus("IN_PROGRESS", new { id = a, version = 1 }, new { id = b, version = 1 });

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        foreach (var task in (await ReadJson(response)).EnumerateArray())
        {
            Assert.AreEqual("IN_PROGRESS", task.GetProperty("status").GetString());
            Assert.AreEqual(2, task.GetProperty("version").GetInt32());
        }
    }

    [TestMethod]
    public async Task OneInvalidTransition_Returns422AndChangesNothing()
    {
        var todo = await CreateTask("Still TODO");
        var inProgress = await CreateTask("Already started");
        await BulkStatus("IN_PROGRESS", new { id = inProgress, version = 1 });

        // TODO -> DONE skips a step, so the whole request must fail.
        var response = await BulkStatus("DONE", new { id = todo, version = 1 }, new { id = inProgress, version = 2 });

        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var errors = (await ReadJson(response)).GetProperty("errors");
        Assert.AreEqual(1, errors.GetArrayLength());
        Assert.AreEqual(todo, errors[0].GetProperty("id").GetInt64());
        Assert.AreEqual("INVALID_TRANSITION", errors[0].GetProperty("code").GetString());

        // The valid task was not changed either.
        Assert.AreEqual("IN_PROGRESS", await StatusOf(inProgress));
        Assert.AreEqual("TODO", await StatusOf(todo));
    }

    [TestMethod]
    public async Task OneStaleVersion_Returns409AndChangesNothing()
    {
        var fresh = await CreateTask("Fresh");
        var stale = await CreateTask("Stale");
        await BulkStatus("IN_PROGRESS", new { id = stale, version = 1 }); // stale is now version 2

        var response = await BulkStatus("IN_PROGRESS", new { id = fresh, version = 1 }, new { id = stale, version = 1 });

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        var errors = (await ReadJson(response)).GetProperty("errors");
        Assert.AreEqual("VERSION_CONFLICT", errors[0].GetProperty("code").GetString());
        Assert.AreEqual("TODO", await StatusOf(fresh));
    }

    [TestMethod]
    public async Task UnknownTask_Returns422AndChangesNothing()
    {
        var real = await CreateTask("Real");

        var response = await BulkStatus("IN_PROGRESS", new { id = real, version = 1 }, new { id = 999_999, version = 1 });

        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var errors = (await ReadJson(response)).GetProperty("errors");
        Assert.AreEqual("NOT_FOUND", errors[0].GetProperty("code").GetString());
        Assert.AreEqual("TODO", await StatusOf(real));
    }

    [TestMethod]
    public async Task DuplicateIds_Returns400()
    {
        var id = await CreateTask("Twice");

        var response = await BulkStatus("IN_PROGRESS", new { id, version = 1 }, new { id, version = 1 });

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [TestMethod]
    public async Task EmptyList_Returns400()
    {
        var response = await BulkStatus("IN_PROGRESS");

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [TestMethod]
    public async Task MoreThan100Tasks_Returns400()
    {
        var items = Enumerable.Range(1, 101).Select(i => (object)new { id = i, version = 1 }).ToArray();

        var response = await BulkStatus("IN_PROGRESS", items);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static Task<HttpResponseMessage> BulkStatus(string status, params object[] items) =>
        _client.PatchAsJsonAsync("/api/tasks/bulk-status", new { status, items });

    private static async Task<long> CreateTask(string title)
    {
        var response = await _client.PostAsJsonAsync("/api/tasks/", new { title });
        response.EnsureSuccessStatusCode();
        return (await ReadJson(response)).GetProperty("id").GetInt64();
    }

    private static async Task<string?> StatusOf(long id) =>
        (await ReadJson(await _client.GetAsync($"/api/tasks/{id}/"))).GetProperty("status").GetString();

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
