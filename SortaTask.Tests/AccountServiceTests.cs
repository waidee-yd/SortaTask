using Microsoft.AspNetCore.Identity;
using NUnit.Framework;
using SortaTask.Models;
using SortaTask.Services;

namespace SortaTask.Tests;

[TestFixture]
public class AccountServiceTests
{
    [Test]
    public async Task Register_ValidCredentials_Succeeds()
    {
        // Arrange
        await using var db = TestDbFactory.Create();
        var service = new AccountService(db, new PasswordHasher<User>());

        // Act
        var reg = await service.RegisterAsync("karl", "karl@example.com", "secret123", "secret123");

        // Assert
        Assert.That(reg.Success, Is.True);
    }

    [Test]
    public async Task Authenticate_ValidCredentials_ReturnsUser()
    {
        // Arrange
        await using var db = TestDbFactory.Create();
        var service = new AccountService(db, new PasswordHasher<User>());
        await service.RegisterAsync("karl", "karl@example.com", "secret123", "secret123");

        // Act
        var auth = await service.AuthenticateAsync("karl", "secret123");

        // Assert
        Assert.That(auth.Success, Is.True);
        Assert.That(auth.User!.Username, Is.EqualTo("karl"));
    }

    [Test]
    public async Task Register_Rejects_Mismatched_Passwords()
    {
        // Arrange
        await using var db = TestDbFactory.Create();
        var service = new AccountService(db, new PasswordHasher<User>());

        // Act
        var reg = await service.RegisterAsync("karl", "karl@example.com", "secret123", "different");

        // Assert
        Assert.That(reg.Success, Is.False);
    }
}
