namespace SortaTask.Services
{
    public interface IAccountService
    {
        Task<AuthResult> AuthenticateAsync(string username, string password);
        Task<AuthResult> RegisterAsync(string username, string email, string password, string confirmPassword);
    }
}