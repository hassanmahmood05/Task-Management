using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace backend.Tests;

[TestClass]
public sealed class TaskLifecycleApiTests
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
    public async Task Create_WithoutStatus_StartsAsTodo()
    {
        var response = await _client.PostAsJsonAsync("/api/tasks/", new { title = "No status sent" });

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var body = await ReadJson(response);
        Assert.AreEqual("TODO", body.GetProperty("status").GetString());
    }

    [TestMethod]
    [DataRow("IN_PROGRESS")]
    [DataRow("DONE")]
    public async Task Create_WithNonTodoStatus_Returns422(string status)
    {
        var response = await _client.PostAsJsonAsync("/api/tasks/", new { title = "Starts late", status });

        await AssertViolation(response, "INVALID_INITIAL_STATUS");
    }

    [TestMethod]
    public async Task Update_FollowsLifecycleToDone()
    {
        var id = await CreateTask("Walk the dog");

        Assert.AreEqual(HttpStatusCode.OK, (await Put(id, "IN_PROGRESS")).StatusCode);
        var done = await Put(id, "DONE");

        Assert.AreEqual(HttpStatusCode.OK, done.StatusCode);
        Assert.AreEqual("DONE", (await ReadJson(done)).GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task Update_SkippingAStep_Returns422AndChangesNothing()
    {
        var id = await CreateTask("Skip ahead");

        await AssertViolation(await Put(id, "DONE", title: "Renamed"), "INVALID_TRANSITION");

        var stored = await ReadJson(await _client.GetAsync($"/api/tasks/{id}/"));
        Assert.AreEqual("TODO", stored.GetProperty("status").GetString());
        Assert.AreEqual("Skip ahead", stored.GetProperty("title").GetString());
    }

    [TestMethod]
    public async Task Update_GoingBackwards_Returns422()
    {
        var id = await CreateTask("Backwards");
        await Put(id, "IN_PROGRESS");

        await AssertViolation(await Put(id, "TODO"), "INVALID_TRANSITION");
    }

    [TestMethod]
    public async Task Update_OfDoneTask_Returns422EvenWithSameStatus()
    {
        var id = await CreateTask("Finished");
        await Put(id, "IN_PROGRESS");
        await Put(id, "DONE");

        await AssertViolation(await Put(id, "DONE", title: "Edited after done"), "TASK_LOCKED");
    }

    [TestMethod]
    public async Task Update_UnknownTask_Returns404()
    {
        var response = await Put(999_999, "IN_PROGRESS");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<long> CreateTask(string title)
    {
        var response = await _client.PostAsJsonAsync("/api/tasks/", new { title });
        response.EnsureSuccessStatusCode();
        return (await ReadJson(response)).GetProperty("id").GetInt64();
    }

    // Sends the task's current version, so these tests exercise only the lifecycle rules.
    private static async Task<HttpResponseMessage> Put(long id, string status, string title = "Task")
    {
        var current = await _client.GetAsync($"/api/tasks/{id}/");
        var version = current.IsSuccessStatusCode ? (await ReadJson(current)).GetProperty("version").GetInt32() : 1;
        return await _client.PutAsJsonAsync($"/api/tasks/{id}/", new { title, status, version });
    }

    private static async Task AssertViolation(HttpResponseMessage response, string expectedCode)
    {
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await ReadJson(response);
        Assert.AreEqual(expectedCode, body.GetProperty("code").GetString());
        Assert.IsFalse(string.IsNullOrWhiteSpace(body.GetProperty("detail").GetString()));
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
