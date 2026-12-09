using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace backend.Tests;

/// <summary>
/// Only a task's owner may update, complete or delete it. Everyone else gets 403 NOT_TASK_OWNER.
/// </summary>
[TestClass]
public sealed class TaskOwnershipApiTests
{
    private static TaskApiFactory _factory = null!;
    private static HttpClient _alice = null!;
    private static HttpClient _bob = null!;
    private static HttpClient _anonymous = null!;

    [ClassInitialize]
    public static void Init(TestContext _)
    {
        _factory = new TaskApiFactory();
        _alice = _factory.CreateClientAs("alice");
        _bob = _factory.CreateClientAs("bob");
        _anonymous = _factory.CreateClient();
    }

    [ClassCleanup]
    public static void Cleanup()
    {
        _alice.Dispose();
        _bob.Dispose();
        _anonymous.Dispose();
        _factory.Dispose();
    }

    [TestMethod]
    public async Task Owner_CanUpdate()
    {
        var id = await CreateTask(_alice, "Alice's task");

        var response = await Put(_alice, id, version: 1, title: "Edited by Alice");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadJson(response);
        Assert.AreEqual("Edited by Alice", body.GetProperty("title").GetString());
        Assert.AreEqual(2, body.GetProperty("version").GetInt32());
        Assert.AreEqual("alice", body.GetProperty("ownerId").GetString());
    }

    [TestMethod]
    public async Task NonOwner_CannotUpdate_Returns403AndChangesNothing()
    {
        var id = await CreateTask(_alice, "Alice's task");

        var response = await Put(_bob, id, version: 1, title: "Hijacked by Bob");

        await AssertNotOwner(response);
        var stored = await Get(id);
        Assert.AreEqual("Alice's task", stored.GetProperty("title").GetString());
        Assert.AreEqual(1, stored.GetProperty("version").GetInt32());
    }

    [TestMethod]
    public async Task NonOwner_CannotComplete_ViaUpdate()
    {
        var id = await CreateTask(_alice, "Almost done");
        (await Put(_alice, id, version: 1, title: "Almost done", status: "IN_PROGRESS")).EnsureSuccessStatusCode();

        var response = await Put(_bob, id, version: 2, title: "Almost done", status: "DONE");

        await AssertNotOwner(response);
        Assert.AreEqual("IN_PROGRESS", (await Get(id)).GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task NonOwner_CannotComplete_ViaBulkStatus()
    {
        var id = await CreateTask(_alice, "Alice's task");

        var response = await BulkStatus(_bob, "IN_PROGRESS", new { id, version = 1 });

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        var errors = (await ReadJson(response)).GetProperty("errors");
        Assert.AreEqual(1, errors.GetArrayLength());
        Assert.AreEqual(id, errors[0].GetProperty("id").GetInt64());
        Assert.AreEqual("NOT_TASK_OWNER", errors[0].GetProperty("code").GetString());
        Assert.AreEqual("TODO", (await Get(id)).GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task BulkStatus_MixedOwnership_Returns403AndChangesNothing()
    {
        var bobs = await CreateTask(_bob, "Bob's task");
        var alices = await CreateTask(_alice, "Alice's task");

        var response = await BulkStatus(_bob, "IN_PROGRESS", new { id = bobs, version = 1 }, new { id = alices, version = 1 });

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        // All-or-nothing: Bob's own task was not changed either.
        Assert.AreEqual("TODO", (await Get(bobs)).GetProperty("status").GetString());
        Assert.AreEqual("TODO", (await Get(alices)).GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task Owner_CanBulkUpdateOwnTasks()
    {
        var a = await CreateTask(_bob, "Bob 1");
        var b = await CreateTask(_bob, "Bob 2");

        var response = await BulkStatus(_bob, "IN_PROGRESS", new { id = a, version = 1 }, new { id = b, version = 1 });

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task NonOwner_CannotDelete()
    {
        var id = await CreateTask(_alice, "Keep me");

        var response = await _bob.DeleteAsync($"/api/tasks/{id}/");

        await AssertNotOwner(response);
        Assert.AreEqual(HttpStatusCode.OK, (await _alice.GetAsync($"/api/tasks/{id}/")).StatusCode);
    }

    [TestMethod]
    public async Task Owner_CanDelete()
    {
        var id = await CreateTask(_alice, "Delete me");

        var response = await _alice.DeleteAsync($"/api/tasks/{id}/");

        Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode);
    }

    [TestMethod]
    public async Task NonOwner_WithStaleVersion_Gets403NotConflict_AndNoTaskCopy()
    {
        var id = await CreateTask(_alice, "Private details");
        (await Put(_alice, id, version: 1, title: "Private details v2")).EnsureSuccessStatusCode();

        // A 409 would send back the current task: a non-owner must be stopped before that.
        var response = await Put(_bob, id, version: 1, title: "Bob");

        var body = await AssertNotOwner(response);
        Assert.IsFalse(body.TryGetProperty("current", out _));
    }

    [TestMethod]
    public async Task Create_IgnoresClientOwnerId()
    {
        var response = await _bob.PostAsJsonAsync("/api/tasks/", new { title = "Pretend", ownerId = "alice" });

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual("bob", (await ReadJson(response)).GetProperty("ownerId").GetString());
    }

    [TestMethod]
    public async Task Update_CannotReassignOwner()
    {
        var id = await CreateTask(_alice, "Mine");

        var response = await _alice.PutAsJsonAsync($"/api/tasks/{id}/",
            new { title = "Mine", status = "TODO", version = 1, ownerId = "bob" });

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("alice", (await Get(id)).GetProperty("ownerId").GetString());
        await AssertNotOwner(await Put(_bob, id, version: 2, title: "Still not Bob's"));
    }

    [TestMethod]
    public async Task MissingUserHeader_Returns401()
    {
        var response = await _anonymous.GetAsync("/api/tasks/");

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.AreEqual("UNAUTHENTICATED", (await ReadJson(response)).GetProperty("code").GetString());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("not a valid id!")]
    public async Task InvalidUserHeader_Returns401(string userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/tasks/")
        {
            Content = JsonContent.Create(new { title = "Nope" })
        };
        request.Headers.TryAddWithoutValidation("X-User-Id", userId);

        var response = await _anonymous.SendAsync(request);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<JsonElement> AssertNotOwner(HttpResponseMessage response)
    {
        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await ReadJson(response);
        Assert.AreEqual("NOT_TASK_OWNER", body.GetProperty("code").GetString());
        return body;
    }

    private static async Task<long> CreateTask(HttpClient client, string title)
    {
        var response = await client.PostAsJsonAsync("/api/tasks/", new { title });
        response.EnsureSuccessStatusCode();
        return (await ReadJson(response)).GetProperty("id").GetInt64();
    }

    private static async Task<JsonElement> Get(long id) =>
        await ReadJson(await _alice.GetAsync($"/api/tasks/{id}/"));

    private static Task<HttpResponseMessage> Put(HttpClient client, long id, int version, string title = "Task", string status = "TODO") =>
        client.PutAsJsonAsync($"/api/tasks/{id}/", new { title, status, version });

    private static Task<HttpResponseMessage> BulkStatus(HttpClient client, string status, params object[] items) =>
        client.PatchAsJsonAsync("/api/tasks/bulk-status", new { status, items });

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
