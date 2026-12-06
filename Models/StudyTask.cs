using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using System.ComponentModel.DataAnnotations;

namespace SortaTask.Models;

public class StudyTask
{
    public int StudyTaskId { get; set; }

    [Required]
    public int UserId { get; set; }

    public int? SubjectId { get; set; }

    [Required]
    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateTimeOffset? DueDate { get; set; }

    public TaskPriority Priority { get; set; } = TaskPriority.Medium;

    public bool IsComplete { get; set; }

    public bool IsInbox { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    [ValidateNever]
    public User User { get; set; } = null!;
    public Subject? Subject { get; set; }
}

public enum TaskPriority
{
    Low,
    Medium,
    High
}
