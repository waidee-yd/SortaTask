using System.ComponentModel.DataAnnotations;

namespace SortaTask.Models;

public class StudyNote
{
    public int StudyNoteId { get; set; }

    [Required]
    public int UserId { get; set; }

    public int? SubjectId { get; set; }

    [Required]
    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [Required]
    public string Contents { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public User User { get; set; } = null!;
    public Subject? Subject { get; set; }
}
