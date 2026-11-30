using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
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

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors("AllowLocalFrontend");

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

var tasks = app.MapGroup("/api/tasks").WithTags("Tasks");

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

tasks.MapPost("/", async (TaskItem input, TaskContext db) =>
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

    input.Version = 1; // new tasks always start at version 1, whatever the client sent

    db.Tasks.Add(input);
    await db.SaveChangesAsync();

    return Results.Created($"/api/tasks/{input.Id}/", input);
});

tasks.MapPut("/{id:long}/", async (long id, TaskItem updated, TaskContext db) =>
{
    // Order of checks: missing version (400), missing task (404), stale version (409),
    // lifecycle rules (422), then field validation (400).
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

    if (existing.Version != updated.Version)
    {
        return VersionConflict(existing);
    }

    if (TaskLifecycle.CheckTransition(existing.Status, updated.Status) is { } violation)
    {
        return Results.UnprocessableEntity(violation);
    }

    var validationResult = ValidateTask(updated);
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
        // Another request saved between our read and our write: the UPDATE matched no row.
        var current = await db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        return current is null
            ? Results.NotFound(new { detail = "Not found" })
            : VersionConflict(current);
    }

    return Results.Ok(existing);
});

tasks.MapDelete("/{id:long}/", async (long id, TaskContext db) =>
{
    var existing = await db.Tasks.FindAsync(id);

    if (existing is null)
    {
        return Results.NotFound(new { detail = "Not found" });
    }

    db.Tasks.Remove(existing);
    await db.SaveChangesAsync();

    return Results.NoContent();
});

app.Run();

static IResult? ValidateTask(TaskItem task)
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

        if (task.Status != TaskManagerBackend.Models.TaskStatus.DONE && dueDateUtc < DateTime.UtcNow)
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

// Exposes the entry point to WebApplicationFactory in the API tests.
public partial class Program { }