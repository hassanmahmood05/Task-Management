namespace TaskManagerBackend.Models;

/// <summary>
/// Body of PATCH /api/tasks/bulk-status: move every listed task to one status.
/// Example: { "status": "IN_PROGRESS", "items": [ { "id": 1, "version": 3 }, { "id": 4, "version": 1 } ] }
/// </summary>
public record BulkStatusRequest(TaskStatus Status, List<BulkStatusItem> Items);

/// <summary>One task to update, with the version the client last read (same rule as PUT).</summary>
public record BulkStatusItem(long Id, int Version);

/// <summary>Why one task in a bulk update could not be changed.</summary>
public record BulkStatusError(long Id, string Code, string Detail);
