using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;
using Microsoft.AspNetCore.Authorization;

namespace SortaTask.Controllers
{
    [Authorize]
    public class StudyTaskController : Controller
    {
        private readonly ApplicationDbContext _context;

        public StudyTaskController(ApplicationDbContext context)
        {
            _context = context;
        }

        private async Task<User?> GetCurrentUserAsync()
        {
            var username = HttpContext.Session.GetString("Username");

            if (string.IsNullOrEmpty(username))
            {
                return null;
            }

            return await _context.Users.FirstOrDefaultAsync(user => user.Username == username);
        }

        public async Task<IActionResult> Index()
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var tasks = await _context.StudyTasks
                .Include(task => task.Subject)
                .Where(task => task.UserId == user.Id)
                .OrderBy(task => task.IsComplete)
                .ThenBy(task => task.DueDate)
                .ToListAsync();

            ViewBag.Subjects = await _context.Subjects
                .Where(subject => subject.UserId == user.Id)
                .OrderBy(subject => subject.Name)
                .ToListAsync();
            return View(tasks);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleComplete(int id)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var task = await _context.StudyTasks
                .FirstOrDefaultAsync(task => task.StudyTaskId == id && task.UserId == user.Id);

            if (task == null)
            {
                return NotFound();
            }

            task.IsComplete = !task.IsComplete;
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Create()
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Title,Description,DueDate,Priority,SubjectId")] StudyTask task)
        {
            var user = await GetCurrentUserAsync();

            if(user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (task.SubjectId.HasValue)
            {
                var ownsSubject = await _context.Subjects.AnyAsync(subject => subject.SubjectId == task.SubjectId && subject.UserId == user.Id);


                if (!ownsSubject)
                {
                    ModelState.AddModelError(nameof(task.SubjectId), "Choose one of your own subjects.");
                }
            }

            if (!ModelState.IsValid)
            {
                return View(task);
            }

            task.UserId = user.Id;
            task.IsInbox = !task.SubjectId.HasValue;

            _context.StudyTasks.Add(task);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));

        }

        public async Task<IActionResult> Edit(int id)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }


            var task = await _context.StudyTasks.FirstOrDefaultAsync(task => task.StudyTaskId == id && task.UserId == user.Id);

            if (task == null)
            {

                return NotFound();
            }

            return View(task);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Title,Description,DueDate,Priority,SubjectId")] StudyTask input)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var task = await _context.StudyTasks.FirstOrDefaultAsync(t => t.StudyTaskId == id && t.UserId == user.Id);

            if (task == null)
            {
                return NotFound();
            }

            if (input.SubjectId.HasValue)
            {
                var ownsSubject = await _context.Subjects.AnyAsync(subject => subject.SubjectId == input.SubjectId.Value && subject.UserId == user.Id);

                if (!ownsSubject)
                {
                    ModelState.AddModelError(nameof(input.SubjectId), "Choose one of your own subjects.");
                }
            }

            if (!ModelState.IsValid)
            {
                return View(task);
            }

            task.Title = input.Title;
            task.Description = input.Description;
            task.DueDate = input.DueDate;
            task.Priority = input.Priority;
            task.SubjectId = input.SubjectId;
            task.IsInbox = !input.SubjectId.HasValue;

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var task = await _context.StudyTasks.FirstOrDefaultAsync(task => task.StudyTaskId == id && task.UserId == user.Id);

            if (task == null)
            {
                return NotFound();
            }

            _context.StudyTasks.Remove(task);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }
    }
}
