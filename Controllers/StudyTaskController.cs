using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SortaTask.Data;
using SortaTask.Models;
using SortaTask.Services;

namespace SortaTask.Controllers
{
    [Authorize]
    public class StudyTaskController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ITaskService _taskService;

        public StudyTaskController(ApplicationDbContext context, ITaskService taskService)
        {
            _context = context;
            _taskService = taskService;
        }

        private async Task<User?> GetCurrentUserAsync()
        {
            var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idValue, out var userId))
                return null;

            return await _context.Users.FirstOrDefaultAsync(user => user.Id == userId);
        }

        private async Task PopulateSubjectsDropDownAsync(int userId, int? selectedSubjectId = null)
        {
            var subjects = await _context.Subjects
                .Where(subject => subject.UserId == userId)
                .OrderBy(subject => subject.Name)
                .ToListAsync();

            ViewBag.Subjects = new SelectList(subjects, nameof(Subject.SubjectId), nameof(Subject.Name), selectedSubjectId);
        }

        public async Task<IActionResult> Index()
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var tasks = await _taskService.GetTasksForUserAsync(user.Id);
            ViewBag.Subjects = await _context.Subjects
                .Where(subject => subject.UserId == user.Id)
                .OrderBy(subject => subject.Name)
                .ToListAsync();

            return View(tasks);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleComplete(int id, int? subjectId = null)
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

            if (subjectId.HasValue && task.SubjectId == subjectId.Value)
                return RedirectToAction("Details", "Subject", new { id = subjectId.Value });

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Create()
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            await PopulateSubjectsDropDownAsync(user.Id);
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Title,Description,DueDate,Priority,SubjectId")] StudyTask task)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            if (!ModelState.IsValid)
            {
                await PopulateSubjectsDropDownAsync(user.Id, task.SubjectId);
                return View(task);
            }

            var result = await _taskService.CreateTaskAsync(user.Id, task);
            if (result.Status == TaskOperationStatus.InvalidSubject)
            {
                ModelState.AddModelError(nameof(task.SubjectId), result.ErrorMessage!);
                await PopulateSubjectsDropDownAsync(user.Id, task.SubjectId);
                return View(task);
            }

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Edit(int id)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var task = await _taskService.GetTaskForUserAsync(user.Id, id);
            if (task == null)
                return NotFound();

            await PopulateSubjectsDropDownAsync(user.Id, task.SubjectId);
            return View(task);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Title,Description,DueDate,Priority,SubjectId")] StudyTask input)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var task = await _taskService.GetTaskForUserAsync(user.Id, id);
            if (task == null)
                return NotFound();

            if (!ModelState.IsValid)
            {
                task.Title = input.Title;
                task.Description = input.Description;
                task.DueDate = input.DueDate;
                task.Priority = input.Priority;
                task.SubjectId = input.SubjectId;
                await PopulateSubjectsDropDownAsync(user.Id, input.SubjectId);
                return View(task);
            }

            var result = await _taskService.UpdateTaskAsync(user.Id, id, input);
            if (result.Status == TaskOperationStatus.NotFound)
                return NotFound();

            if (result.Status == TaskOperationStatus.InvalidSubject)
            {
                ModelState.AddModelError(nameof(input.SubjectId), result.ErrorMessage!);
                task.Title = input.Title;
                task.Description = input.Description;
                task.DueDate = input.DueDate;
                task.Priority = input.Priority;
                task.SubjectId = input.SubjectId;
                await PopulateSubjectsDropDownAsync(user.Id, input.SubjectId);
                return View(task);
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var deleted = await _taskService.DeleteTaskAsync(user.Id, id);
            if (!deleted)
                return NotFound();

            return RedirectToAction(nameof(Index));
        }
    }
}