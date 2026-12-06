using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using System.ComponentModel.DataAnnotations;

namespace SortaTask.Models;

public class Subject
{
    public int SubjectId { get; set; }

    [Required]
    public int UserId { get; set; }

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(32)]
    public string? ColorTag { get; set; }

    [ValidateNever]
    public User User { get; set; } = null!;
    public ICollection<StudyTask> StudyTasks { get; set; } = new List<StudyTask>();
    public ICollection<StudyNote> StudyNotes { get; set; } = new List<StudyNote>();
}
