using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;

namespace SortaTask.Services
{
    public class SubjectService : ISubjectService
    {
        private readonly ApplicationDbContext _context;

        public SubjectService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<Subject>> GetSubjectsForUserAsync(int userId)
        {
            return await _context.Subjects
                .Where(subject => subject.UserId == userId)
                .OrderBy(subject => subject.Name)
                .ToListAsync();
        }

        public async Task CreateSubjectAsync(int userId, Subject subject)
        {
            subject.UserId = userId;
            _context.Subjects.Add(subject);
            await _context.SaveChangesAsync();
        }
    }
}