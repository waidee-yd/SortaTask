using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;

namespace SortaTask.Controllers
{
    [Authorize]
    public class SubjectController : Controller
    {
        private readonly ApplicationDbContext _context;


        public SubjectController(ApplicationDbContext context, UserManager<IdentityUser> userManager)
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

            var subjects = await _context.Subjects.Where(subject => subject.UserId == user.Id).OrderBy(subject => subject.Name).ToListAsync();
            return View(subjects);
        }

        public IActionResult Create()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Name,ColorTag")] Subject subject)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (!ModelState.IsValid)
            {
                return View(subject);
            }

            subject.UserId = user.Id;

            _context.Subjects.Add(subject);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

    }
}
