using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;

namespace SortaTask.Services
{
    public class HomeService : IHomeService
    {
        private readonly ApplicationDbContext _context;

        public HomeService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<Subject>> GetSubjectsForUserAsync(int userId)
        {
            return await _context.Subjects
                .Where(s => s.UserId == userId)
                .ToListAsync();
        }

        public async Task QuickAddAsync(int userId, string? itemType, string? title, int? subjectId)
        {
            if (string.IsNullOrWhiteSpace(title))
                return;

            var cleanTitle = title.Trim();

            if (string.Equals(itemType, "Note", StringComparison.OrdinalIgnoreCase))
            {
                _context.StudyNotes.Add(new StudyNote
                {
                    UserId = userId,
                    Title = cleanTitle,
                    Contents = cleanTitle,
                    SubjectId = subjectId,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                });
            }
            else
            {
                _context.StudyTasks.Add(new StudyTask
                {
                    UserId = userId,
                    Title = cleanTitle,
                    SubjectId = subjectId,
                    IsInbox = subjectId == null,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            }

            await _context.SaveChangesAsync();
        }

        public async Task<InboxData> GetInboxDataAsync(int userId)
        {
            var inboxTasks = await _context.StudyTasks
                .Where(t => t.UserId == userId && (t.SubjectId == null || t.IsInbox))
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();

            var inboxNotes = await _context.StudyNotes
                .Where(n => n.UserId == userId && n.SubjectId == null)
                .OrderByDescending(n => n.CreatedAt)
                .ToListAsync();

            var subjects = await _context.Subjects
                .Where(s => s.UserId == userId)
                .OrderBy(s => s.Name)
                .ToListAsync();

            return new InboxData(inboxTasks, inboxNotes, subjects);
        }

        public async Task AssignSubjectAsync(int userId, string? itemType, int itemId, int subjectId)
        {
            var ownsSubject = await _context.Subjects
                .AnyAsync(s => s.SubjectId == subjectId && s.UserId == userId);
            if (!ownsSubject)
                return;

            if (string.Equals(itemType, "Note", StringComparison.OrdinalIgnoreCase))
            {
                var note = await _context.StudyNotes
                    .FirstOrDefaultAsync(n => n.StudyNoteId == itemId && n.UserId == userId);
                if (note != null)
                {
                    note.SubjectId = subjectId;
                    note.UpdatedAt = DateTimeOffset.UtcNow;
                    await _context.SaveChangesAsync();
                }
            }
            else
            {
                var task = await _context.StudyTasks
                    .FirstOrDefaultAsync(t => t.StudyTaskId == itemId && t.UserId == userId);
                if (task != null)
                {
                    task.SubjectId = subjectId;
                    task.IsInbox = false;
                    await _context.SaveChangesAsync();
                }
            }
        }
    }
}