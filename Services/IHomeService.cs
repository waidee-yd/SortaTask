using SortaTask.Models;

namespace SortaTask.Services
{
    public record InboxData(
        List<StudyTask> Tasks,
        List<StudyNote> Notes,
        List<Subject> Subjects);

    public interface IHomeService
    {
        Task<List<Subject>> GetSubjectsForUserAsync(int userId);
        Task<List<SubjectDashboardItem>> GetDashboardSubjectsAsync(int userId);
        Task<(int TaskCount, int NoteCount)> GetContentCountsForUserAsync(int userId);
        Task<bool> QuickAddAsync(int userId, string? itemType, string? title, int? subjectId);
        Task<InboxData> GetInboxDataAsync(int userId);
        Task AssignSubjectAsync(int userId, string? itemType, int itemId, int subjectId);
    }
}