using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskManagerBackend.Data;

namespace backend.Tests;

/// <summary>
/// Hosts the real API in memory, pointed at a throwaway SQLite file
/// so tests never touch the app's own database.
/// </summary>
public sealed class TaskApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"taskapi-tests-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<TaskContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<TaskContext>>();
            services.AddDbContext<TaskContext>(options => options.UseSqlite($"Data Source={_dbPath}"));
        });
    }

    /// <summary>A client that acts as the given user on every request (sends X-User-Id).</summary>
    public HttpClient CreateClientAs(string userId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", userId);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _dbPath, $"{_dbPath}-shm", $"{_dbPath}-wal" })
        {
            File.Delete(file);
        }
    }
}
