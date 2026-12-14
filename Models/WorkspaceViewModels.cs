namespace SortaTask.Models;

public sealed class DashboardViewModel
{
    public string Username { get; init; } = "Student";
    public int TaskCount { get; init; }
    public int NoteCount { get; init; }
    public IReadOnlyList<SubjectDashboardItem> Subjects { get; init; } = Array.Empty<SubjectDashboardItem>();
}

public sealed class SubjectDashboardItem
{
    public required Subject Subject { get; init; }
    public int TaskCount { get; init; }
    public int NoteCount { get; init; }
}

public sealed class SubjectWorkspaceViewModel
{
    public required Subject Subject { get; init; }
    public IReadOnlyList<StudyTask> Tasks { get; init; } = Array.Empty<StudyTask>();
    public IReadOnlyList<StudyNote> Notes { get; init; } = Array.Empty<StudyNote>();
}
