using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace backend.Tests;

[TestClass]
public sealed class TaskConcurrencyApiTests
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
    public async Task Create_StartsAtVersion1_IgnoringClientValue()
    {
        var response = await _client.PostAsJsonAsync("/api/tasks/", new { title = "New", version = 42 });

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual(1, (await ReadJson(response)).GetProperty("version").GetInt32());
    }

    [TestMethod]
    public async Task Update_WithCurrentVersion_SucceedsAndIncrementsVersion()
    {
        var id = await CreateTask("Versioned");

        var first = await Put(id, version: 1, title: "Edit one");
        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
        Assert.AreEqual(2, (await ReadJson(first)).GetProperty("version").GetInt32());

        var second = await Put(id, version: 2, title: "Edit two");
        Assert.AreEqual(HttpStatusCode.OK, second.StatusCode);
        Assert.AreEqual(3, (await ReadJson(second)).GetProperty("version").GetInt32());
    }

    [TestMethod]
    public async Task Update_WithStaleVersion_Returns409AndChangesNothing()
    {
        var id = await CreateTask("Original");
        await Put(id, version: 1, title: "Saved by someone else");

        var stale = await Put(id, version: 1, title: "My late edit");

        Assert.AreEqual(HttpStatusCode.Conflict, stale.StatusCode);
        var body = await ReadJson(stale);
        Assert.AreEqual("VERSION_CONFLICT", body.GetProperty("code").GetString());
        var current = body.GetProperty("current");
        Assert.AreEqual("Saved by someone else", current.GetProperty("title").GetString());
        Assert.AreEqual(2, current.GetProperty("version").GetInt32());

        var stored = await ReadJson(await _client.GetAsync($"/api/tasks/{id}/"));
        Assert.AreEqual("Saved by someone else", stored.GetProperty("title").GetString());
        Assert.AreEqual(2, stored.GetProperty("version").GetInt32());
    }

    [TestMethod]
    public async Task TwoClientsEditingTheSameTask_SecondOneGets409()
    {
        var id = await CreateTask("Shared");
        var seenByA = (await ReadJson(await _client.GetAsync($"/api/tasks/{id}/"))).GetProperty("version").GetInt32();
        var seenByB = (await ReadJson(await _client.GetAsync($"/api/tasks/{id}/"))).GetProperty("version").GetInt32();

        var saveA = await Put(id, seenByA, title: "A's edit");
        var saveB = await Put(id, seenByB, title: "B's edit");

        Assert.AreEqual(HttpStatusCode.OK, saveA.StatusCode);
        Assert.AreEqual(HttpStatusCode.Conflict, saveB.StatusCode);
    }

    [TestMethod]
    public async Task Update_StaleVersion_ConflictWinsOverLifecycleError()
    {
        var id = await CreateTask("Order of checks");
        await Put(id, version: 1, title: "Bumped");

        // Stale version AND an invalid jump to DONE: the client must reload first, so 409.
        var response = await Put(id, version: 1, status: "DONE");

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
    }

    [TestMethod]
    public async Task Update_UnknownTask_Returns404NotConflict()
    {
        var response = await Put(999_999, version: 1);

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    [TestMethod]
    public async Task Update_WithoutVersion_Returns400()
    {
        var id = await CreateTask("No version");

        var response = await _client.PutAsJsonAsync($"/api/tasks/{id}/", new { title = "Edit", status = "TODO" });

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<long> CreateTask(string title)
    {
        var response = await _client.PostAsJsonAsync("/api/tasks/", new { title });
        response.EnsureSuccessStatusCode();
        return (await ReadJson(response)).GetProperty("id").GetInt64();
    }

    private static Task<HttpResponseMessage> Put(long id, int version, string title = "Task", string status = "TODO") =>
        _client.PutAsJsonAsync($"/api/tasks/{id}/", new { title, status, version });

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
