using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using TaskManagerBackend.Auth;
using TaskManagerBackend.Data;
using TaskManagerBackend.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

// The database lives only in the Data folder.
var dataDir = Path.Combine(builder.Environment.ContentRootPath, "Data");
Directory.CreateDirectory(dataDir);
var dbPath = Path.Combine(dataDir, "appdb.db");

builder.Services.AddDbContext<TaskContext>(options =>
    options.UseSqlite($"Data Source={dbPath}"));

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowLocalFrontend", policy =>
        policy.WithOrigins(
                "http://localhost:4200",
                "http://127.0.0.1:4200",
                "http://localhost:5173",
                "http://127.0.0.1:5173")
              .AllowAnyHeader()
              .AllowAnyMethod());
});

// Who is calling: the X-User-Id header, checked once here. Endpoints get the user from ICurrentUser.
builder.Services
    .AddAuthentication(UserHeaderAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, UserHeaderAuthenticationHandler>(
        UserHeaderAuthenticationHandler.SchemeName, _ => { });
builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors("AllowLocalFrontend");
app.UseAuthentication();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<TaskContext>();
    db.Database.EnsureCreated();
    DbSeeder.Initialize(db);
}

app.MapGet("/", () => Results.Ok(new
{
    name = "Task Manager API",
    version = "v1",
    framework = ".NET 10"
}));

// Every task endpoint needs a user (401 without one). Anyone can read tasks;
// only the owner can change or delete one (403, checked with TaskOwnership).
var tasks = app.MapGroup("/api/tasks").WithTags("Tasks").RequireAuthorization();

tasks.MapGet("/", async (TaskContext db) =>
{
    var items = await db.Tasks
        .OrderBy(t => t.Id)
        .ToListAsync();

    return Results.Ok(items);
});

tasks.MapGet("/{id:long}/", async (long id, TaskContext db) =>
{
    var task = await db.Tasks.FindAsync(id);
    return task is null
        ? Results.NotFound(new { detail = "Not found" })
        : Results.Ok(task);
});

tasks.MapPost("/", async (TaskItem input, TaskContext db, ICurrentUser user) =>
{
    if (TaskLifecycle.CheckCreate(input.Status) is { } violation)
    {
        return Results.UnprocessableEntity(violation);
    }

    var validationResult = ValidateTask(input);
    if (validationResult is not null)
    {
        return validationResult;
    }

    input.Id = 0; // the database assigns ids; a client-chosen id could take over a deleted task's id
    input.Version = 1; // new tasks always start at version 1, whatever the client sent
    input.OwnerId = user.Id; // the caller owns what they create; the body can't name an owner

    db.Tasks.Add(input);
    await db.SaveChangesAsync();

    return Results.Created($"/api/tasks/{input.Id}/", input);
});

tasks.MapPut("/{id:long}/", async (long id, TaskItem updated, TaskContext db, ICurrentUser user) =>
{
    // Order of checks: missing version (400), missing task (404), not the owner (403),
    // stale version (409), lifecycle rules (422), then field validation (400).
    // Ownership comes before the version check because a 409 returns the task's current copy.
    // Versions start at 1, so 0 means the client did not send one.
    if (updated.Version < 1)
    {
        return Results.BadRequest(new { detail = "Version is required" });
    }

    var existing = await db.Tasks.FindAsync(id);

    if (existing is null)
    {
        return Results.NotFound(new { detail = "Not found" });
    }

    if (TaskOwnership.Check(existing, user.Id) is { } notOwner)
    {
        return NotOwner(notOwner);
    }

    if (existing.Version != updated.Version)
    {
        return VersionConflict(existing);
    }

    if (TaskLifecycle.CheckTransition(existing.Status, updated.Status) is { } violation)
    {
        return Results.UnprocessableEntity(violation);
    }

    // Overdue tasks must stay editable, so only check for a past due date if it was changed.
    // The form sends whole minutes only, so the dates are compared to the minute.
    const string minuteFormat = "yyyy-MM-dd HH:mm";
    var dueDateChanged = updated.DueDate?.ToUniversalTime().ToString(minuteFormat)
                         != existing.DueDate?.ToString(minuteFormat);

    var validationResult = ValidateTask(updated, checkPastDueDate: dueDateChanged);
    if (validationResult is not null)
    {
        return validationResult;
    }

    existing.Title = updated.Title;
    existing.Description = updated.Description;
    existing.Status = updated.Status;
    existing.DueDate = updated.DueDate;
    existing.Version++; // every successful update gets a new version

    try
    {
        await db.SaveChangesAsync();
    }
    catch (DbUpdateConcurrencyException)
    {
        // The UPDATE matched no row (id + version + owner): someone changed or replaced the task.
        return await LostWriteRace(db, id, user.Id);
    }

    return Results.Ok(existing);
});

// Moves several tasks to one status. All-or-nothing: every task is checked first,
// and if any one of them fails, no task is changed.
tasks.MapPatch("/bulk-status", async (BulkStatusRequest request, TaskContext db, ICurrentUser user) =>
{
    // 1. Check the request itself.
    if (request.Items is null || request.Items.Count == 0)
    {
        return Results.BadRequest(new { detail = "Select at least one task" });
    }

    if (request.Items.Count > 100)
    {
        return Results.BadRequest(new { detail = "You can update at most 100 tasks at once" });
    }

    var ids = request.Items.Select(item => item.Id).ToList();
    if (ids.Distinct().Count() != ids.Count)
    {
        return Results.BadRequest(new { detail = "Each task can only be listed once" });
    }

    // 2. Load all the tasks in one query.
    var tasksById = await db.Tasks
        .Where(t => ids.Contains(t.Id))
        .ToDictionaryAsync(t => t.Id);

    // 3. Check every task and collect all the problems, so the user sees them all at once.
    var errors = new List<BulkStatusError>();

    foreach (var item in request.Items)
    {
        if (!tasksById.TryGetValue(item.Id, out var task))
        {
            errors.Add(new BulkStatusError(item.Id, "NOT_FOUND", "Task not found."));
            continue;
        }

        if (TaskOwnership.Check(task, user.Id) is { } notOwner)
        {
            errors.Add(new BulkStatusError(item.Id, notOwner.Code, notOwner.Detail));
            continue;
        }

        if (task.Version != item.Version)
        {
            errors.Add(new BulkStatusError(item.Id, "VERSION_CONFLICT", "This task was changed by someone else."));
            continue;
        }

        var violation = TaskLifecycle.CheckTransition(task.Status, request.Status);
        if (violation is not null)
        {
            errors.Add(new BulkStatusError(item.Id, violation.Code, violation.Detail));
        }
    }

    // 4. Any problem means nothing is saved. Someone else's task is a 403, a stale version
    //    is a 409 (reload first), anything else is a 422 (the change itself is not allowed).
    if (errors.Count > 0)
    {
        var statusCode =
            errors.Any(e => e.Code == TaskOwnership.NotTaskOwner) ? StatusCodes.Status403Forbidden
            : errors.Any(e => e.Code == "VERSION_CONFLICT") ? StatusCodes.Status409Conflict
            : StatusCodes.Status422UnprocessableEntity;

        return Results.Json(new { detail = "No tasks were updated.", errors }, statusCode: statusCode);
    }

    // 5. Everything is valid: update all tasks and save once.
    foreach (var task in tasksById.Values)
    {
        task.Status = request.Status;
        task.Version++;
    }

    try
    {
        // One SaveChanges call runs as one database transaction: all rows are saved, or none are.
        await db.SaveChangesAsync();
    }
    catch (DbUpdateConcurrencyException)
    {
        // Someone changed or replaced one of these tasks between our check and our save
        // (the UPDATE also matches the owner, so another user's task is never changed).
        // No task data is returned, so nothing needs re-checking here.
        return Results.Conflict(new { detail = "One or more tasks were changed by someone else. No tasks were updated." });
    }

    return Results.Ok(tasksById.Values.OrderBy(t => t.Id));
});

tasks.MapDelete("/{id:long}/", async (long id, TaskContext db, ICurrentUser user) =>
{
    var existing = await db.Tasks.FindAsync(id);

    if (existing is null)
    {
        return Results.NotFound(new { detail = "Not found" });
    }

    if (TaskOwnership.Check(existing, user.Id) is { } notOwner)
    {
        return NotOwner(notOwner);
    }

    db.Tasks.Remove(existing);

    try
    {
        await db.SaveChangesAsync();
    }
    catch (DbUpdateConcurrencyException)
    {
        // The DELETE matched no row (id + version + owner): someone changed or replaced the task.
        return await LostWriteRace(db, id, user.Id);
    }

    return Results.NoContent();
});

app.Run();

static IResult? ValidateTask(TaskItem task, bool checkPastDueDate = true)
{
    task.Title = (task.Title ?? string.Empty).Trim();
    task.Description = string.IsNullOrWhiteSpace(task.Description)
        ? null
        : task.Description.Trim();

    if (string.IsNullOrWhiteSpace(task.Title))
    {
        return Results.BadRequest(new { detail = "Title is required" });
    }

    if (task.Title.Length > 255)
    {
        return Results.BadRequest(new { detail = "Title must be 255 characters or fewer" });
    }

    if (task.DueDate.HasValue)
    {
        var dueDateUtc = task.DueDate.Value.Kind switch
        {
            DateTimeKind.Utc => task.DueDate.Value,
            DateTimeKind.Local => task.DueDate.Value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(task.DueDate.Value, DateTimeKind.Utc)
        };

        task.DueDate = dueDateUtc;

        if (checkPastDueDate && task.Status != TaskManagerBackend.Models.TaskStatus.DONE && dueDateUtc < DateTime.UtcNow)
        {
            return Results.BadRequest(new
            {
                dueDate = "Past due date/time is only allowed for completed tasks."
            });
        }
    }

    return null;
}

// 409 with the server's current copy, so the client can show what changed and retry from it.
static IResult VersionConflict(TaskItem current) => Results.Conflict(new
{
    code = "VERSION_CONFLICT",
    detail = "This task was changed by someone else. Load the latest version and try again.",
    current
});

// A write lost a race: the row changed between our checks and our save. Load what is there now and
// check ownership again before showing it. The id may now belong to another user's task, which must
// not be sent back as "the current copy" of the caller's task.
static async Task<IResult> LostWriteRace(TaskContext db, long id, string userId)
{
    var current = await db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);

    if (current is null)
    {
        return Results.NotFound(new { detail = "Not found" });
    }

    return TaskOwnership.Check(current, userId) is { } notOwner
        ? NotOwner(notOwner)
        : VersionConflict(current);
}

// 403 for every attempt to change someone else's task: same body from every endpoint.
static IResult NotOwner(OwnershipViolation violation) =>
    Results.Json(violation, statusCode: StatusCodes.Status403Forbidden);

// Exposes the entry point to WebApplicationFactory in the API tests.
public partial class Program { }