using SortaTask.Models;

namespace SortaTask.Services
{
    public interface ISubjectService
    {
        Task<List<Subject>> GetSubjectsForUserAsync(int userId);
        Task CreateSubjectAsync(int userId, Subject subject);
    }
}