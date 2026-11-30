namespace TaskManagerBackend.Models;

/// <summary>
/// Status lifecycle rules: tasks start as TODO, move forward one step at a time
/// (TODO -> IN_PROGRESS -> DONE), and DONE tasks are locked.
/// Kept free of EF/HTTP concerns so it can be unit tested and reused by every endpoint.
/// </summary>
public static class TaskLifecycle
{
    public const string InvalidInitialStatus = "INVALID_INITIAL_STATUS";
    public const string InvalidTransition = "INVALID_TRANSITION";
    public const string TaskLocked = "TASK_LOCKED";

    public const TaskStatus InitialStatus = TaskStatus.TODO;

    public static bool IsLocked(TaskStatus status) => status == TaskStatus.DONE;

    public static TaskStatus? NextStatus(TaskStatus status) => status switch
    {
        TaskStatus.TODO => TaskStatus.IN_PROGRESS,
        TaskStatus.IN_PROGRESS => TaskStatus.DONE,
        _ => null
    };

    /// <summary>
    /// Keeping the same status (to edit other fields) is allowed unless the task is locked.
    /// </summary>
    public static bool CanTransition(TaskStatus from, TaskStatus to) =>
        CheckTransition(from, to) is null;

    public static LifecycleViolation? CheckCreate(TaskStatus requested) =>
        requested == InitialStatus
            ? null
            : new LifecycleViolation(
                InvalidInitialStatus,
                null,
                requested,
                $"New tasks must start as {InitialStatus}.");

    public static LifecycleViolation? CheckTransition(TaskStatus from, TaskStatus to)
    {
        if (IsLocked(from))
        {
            return new LifecycleViolation(
                TaskLocked,
                from,
                to,
                $"Task is {from} and can no longer be changed.");
        }

        if (from == to || NextStatus(from) == to)
        {
            return null;
        }

        return new LifecycleViolation(
            InvalidTransition,
            from,
            to,
            $"Status can only move from {from} to {NextStatus(from)}, not to {to}.");
    }
}

/// <summary>Body of a 422 response when a lifecycle rule is broken.</summary>
public sealed record LifecycleViolation(string Code, TaskStatus? From, TaskStatus To, string Detail);
