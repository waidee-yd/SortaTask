using SortaTask.Models;

namespace SortaTask.Services
{
    public enum NoteOperationStatus
    {
        Success,
        NotFound,
        InvalidSubject
    }

    public record NoteOperationResult(NoteOperationStatus Status, string? ErrorMessage = null);

    public interface INoteService
    {
        Task<List<StudyNote>> GetNotesForUserAsync(int userId);
        Task<StudyNote?> GetNoteForUserAsync(int userId, int id);
        Task<NoteOperationResult> CreateNoteAsync(int userId, StudyNote note);
        Task<NoteOperationResult> UpdateNoteAsync(int userId, int id, StudyNote input);
        Task<bool> DeleteNoteAsync(int userId, int id);
    }
}