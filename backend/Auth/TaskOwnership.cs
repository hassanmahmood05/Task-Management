using TaskManagerBackend.Models;

namespace TaskManagerBackend.Auth;

/// <summary>
/// Ownership rule: only the user who created a task may change or delete it.
/// Kept free of EF/HTTP concerns, like TaskLifecycle, so every endpoint uses the same check.
/// </summary>
public static class TaskOwnership
{
    public const string NotTaskOwner = "NOT_TASK_OWNER";

    public static bool IsOwner(TaskItem task, string userId) =>
        !string.IsNullOrEmpty(task.OwnerId) && string.Equals(task.OwnerId, userId, StringComparison.Ordinal);

    public static OwnershipViolation? Check(TaskItem task, string userId) =>
        IsOwner(task, userId)
            ? null
            : new OwnershipViolation(NotTaskOwner, task.Id, "Only the task's owner can change it.");
}

/// <summary>Body of a 403 response when someone other than the owner tries to change a task.</summary>
public sealed record OwnershipViolation(string Code, long Id, string Detail);
