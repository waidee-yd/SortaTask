using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;

namespace SortaTask.Services
{
    public class TaskService : ITaskService
    {
        private readonly ApplicationDbContext _context;

        public TaskService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<StudyTask>> GetTasksForUserAsync(int userId)
        {
            return await _context.StudyTasks
                .Where(task => task.UserId == userId)
                .OrderBy(task => task.DueDate)
                .ToListAsync();
        }

        public async Task<StudyTask?> GetTaskForUserAsync(int userId, int id)
        {
            return await _context.StudyTasks
                .FirstOrDefaultAsync(task => task.StudyTaskId == id && task.UserId == userId);
        }

        public async Task<TaskOperationResult> CreateTaskAsync(int userId, StudyTask task)
        {
            if (task.SubjectId.HasValue)
            {
                var ownsSubject = await _context.Subjects
                    .AnyAsync(subject => subject.SubjectId == task.SubjectId.Value && subject.UserId == userId);

                if (!ownsSubject)
                    return new TaskOperationResult(TaskOperationStatus.InvalidSubject, "Choose one of your own subjects.");
            }

            task.UserId = userId;
            task.IsInbox = !task.SubjectId.HasValue;

            _context.StudyTasks.Add(task);
            await _context.SaveChangesAsync();

            return new TaskOperationResult(TaskOperationStatus.Success);
        }

        public async Task<TaskOperationResult> UpdateTaskAsync(int userId, int id, StudyTask input)
        {
            var task = await GetTaskForUserAsync(userId, id);
            if (task == null)
                return new TaskOperationResult(TaskOperationStatus.NotFound);

            if (input.SubjectId.HasValue)
            {
                var ownsSubject = await _context.Subjects
                    .AnyAsync(subject => subject.SubjectId == input.SubjectId.Value && subject.UserId == userId);

                if (!ownsSubject)
                    return new TaskOperationResult(TaskOperationStatus.InvalidSubject, "Choose one of your own subjects.");
            }

            task.Title = input.Title;
            task.Description = input.Description;
            task.DueDate = input.DueDate;
            task.Priority = input.Priority;
            task.SubjectId = input.SubjectId;
            task.IsInbox = !input.SubjectId.HasValue;

            await _context.SaveChangesAsync();
            return new TaskOperationResult(TaskOperationStatus.Success);
        }

        public async Task<bool> DeleteTaskAsync(int userId, int id)
        {
            var task = await GetTaskForUserAsync(userId, id);
            if (task == null)
                return false;

            _context.StudyTasks.Remove(task);
            await _context.SaveChangesAsync();
            return true;
        }
    }
}