using System.ComponentModel.DataAnnotations;

namespace SortaTask.Models;

public class User
{
    public int Id { get; set; }

    [Required]
    [MaxLength(50)]
    public string Username { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(254)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MaxLength(255)]
    public string PasswordHash { get; set; } = string.Empty;

    public ICollection<Subject> Subjects { get; set; } = new List<Subject>();
    public ICollection<StudyTask> StudyTasks { get; set; } = new List<StudyTask>();
    public ICollection<StudyNote> StudyNotes { get; set; } = new List<StudyNote>();
}
