using SortaTask.Models;

namespace SortaTask.Services
{
    public record AuthResult(bool Success, string? ErrorMessage, User? User);
}