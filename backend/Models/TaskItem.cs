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
    /// Optimistic concurrency: new tasks get 1 and the API adds 1 on every update.
    /// Clients send back the version they last read; a different one means someone else saved first.
    /// 0 means the client did not send one.
    /// </summary>
    public int Version { get; set; }
}
