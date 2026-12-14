using SortaTask.Models;

namespace SortaTask.Services
{
    public enum TaskOperationStatus
    {
        Success,
        NotFound,
        InvalidSubject
    }

    public record TaskOperationResult(TaskOperationStatus Status, string? ErrorMessage = null);

    public interface ITaskService
    {
        Task<List<StudyTask>> GetTasksForUserAsync(int userId);
        Task<StudyTask?> GetTaskForUserAsync(int userId, int id);
        Task<TaskOperationResult> CreateTaskAsync(int userId, StudyTask task);
        Task<TaskOperationResult> UpdateTaskAsync(int userId, int id, StudyTask input);
        Task<bool> DeleteTaskAsync(int userId, int id);
    }
}