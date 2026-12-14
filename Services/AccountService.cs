using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;

namespace SortaTask.Services
{
    public class AccountService : IAccountService
    {
        private readonly ApplicationDbContext _context;
        private readonly IPasswordHasher<User> _passwordHasher;

        public AccountService(ApplicationDbContext context, IPasswordHasher<User> passwordHasher)
        {
            _context = context;
            _passwordHasher = passwordHasher;
        }

        public async Task<AuthResult> AuthenticateAsync(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                return new AuthResult(false, "Username and password are required.", null);

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Username == username);
            if (user == null)
                return new AuthResult(false, "Invalid username or password.", null);

            var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
            if (result == PasswordVerificationResult.Failed)
                return new AuthResult(false, "Invalid username or password.", null);

            return new AuthResult(true, null, user);
        }

        public async Task<AuthResult> RegisterAsync(string username, string email, string password, string confirmPassword)
        {
            if (string.IsNullOrWhiteSpace(username)
                || string.IsNullOrWhiteSpace(email)
                || string.IsNullOrWhiteSpace(password)
                || string.IsNullOrWhiteSpace(confirmPassword))
                return new AuthResult(false, "All fields are required.", null);

            if (password != confirmPassword)
                return new AuthResult(false, "Passwords do not match.", null);

            var cleanUsername = username.Trim();
            var cleanEmail = email.Trim();

            var exists = await _context.Users.AnyAsync(u => u.Username == cleanUsername || u.Email == cleanEmail);
            if (exists)
                return new AuthResult(false, "Username or email is already in use.", null);

            var user = new User
            {
                Username = cleanUsername,
                Email = cleanEmail
            };
            user.PasswordHash = _passwordHasher.HashPassword(user, password);

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            return new AuthResult(true, null, user);
        }
    }
}