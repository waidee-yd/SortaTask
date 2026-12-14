using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;

namespace SortaTask.Services
{
    public class NoteService : INoteService
    {
        private readonly ApplicationDbContext _context;

        public NoteService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<StudyNote>> GetNotesForUserAsync(int userId)
        {
            return await _context.StudyNotes
                .Where(note => note.UserId == userId)
                .OrderBy(note => note.Title)
                .ToListAsync();
        }

        public async Task<StudyNote?> GetNoteForUserAsync(int userId, int id)
        {
            return await _context.StudyNotes
                .FirstOrDefaultAsync(note => note.StudyNoteId == id && note.UserId == userId);
        }

        public async Task<NoteOperationResult> CreateNoteAsync(int userId, StudyNote note)
        {
            if (note.SubjectId.HasValue)
            {
                var ownsSubject = await _context.Subjects
                    .AnyAsync(subject => subject.SubjectId == note.SubjectId.Value && subject.UserId == userId);

                if (!ownsSubject)
                    return new NoteOperationResult(NoteOperationStatus.InvalidSubject, "Choose one of your own subjects.");
            }

            note.UserId = userId;
            _context.StudyNotes.Add(note);
            await _context.SaveChangesAsync();

            return new NoteOperationResult(NoteOperationStatus.Success);
        }

        public async Task<NoteOperationResult> UpdateNoteAsync(int userId, int id, StudyNote input)
        {
            var note = await GetNoteForUserAsync(userId, id);
            if (note == null)
                return new NoteOperationResult(NoteOperationStatus.NotFound);

            if (input.SubjectId.HasValue)
            {
                var ownsSubject = await _context.Subjects
                    .AnyAsync(subject => subject.SubjectId == input.SubjectId.Value && subject.UserId == userId);

                if (!ownsSubject)
                    return new NoteOperationResult(NoteOperationStatus.InvalidSubject, "Choose one of your own subjects.");
            }

            note.Title = input.Title;
            note.Contents = input.Contents;
            note.SubjectId = input.SubjectId;

            await _context.SaveChangesAsync();
            return new NoteOperationResult(NoteOperationStatus.Success);
        }

        public async Task<bool> DeleteNoteAsync(int userId, int id)
        {
            var note = await GetNoteForUserAsync(userId, id);
            if (note == null)
                return false;

            _context.StudyNotes.Remove(note);
            await _context.SaveChangesAsync();
            return true;
        }
    }
}