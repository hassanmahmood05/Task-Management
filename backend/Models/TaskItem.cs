using System.ComponentModel.DataAnnotations;

namespace TaskManagerBackend.Models;

public class TaskItem
{
    [Key]
    public long Id { get; set; }

    [Required]
    [MaxLength(255)]
    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    [Required]
    public TaskStatus Status { get; set; } = TaskStatus.TODO;

    public DateTime? DueDate { get; set; }

    /// <summary>
    /// Id of the user who created the task. Server-owned: the setter is not public, so it is
    /// returned in responses but never read from a request body. Set only when the task is created.
    /// </summary>
    [Required]
    [MaxLength(64)]
    public string OwnerId { get; internal set; } = string.Empty;

    /// <summary>
    /// Optimistic concurrency: new tasks get 1 and the API adds 1 on every update.
    /// Clients send back the version they last read; a different one means someone else saved first.
    /// 0 means the client did not send one.
    /// </summary>
    public int Version { get; set; }
}
