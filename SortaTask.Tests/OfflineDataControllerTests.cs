using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NUnit.Framework;
using SortaTask.Controllers;
using SortaTask.Models;

namespace SortaTask.Tests;

[TestFixture]
public class OfflineDataControllerTests
{
    private static OfflineDataController CreateController(Data.ApplicationDbContext db, int? userId)
    {
        var claims = userId.HasValue
            ? [new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString())]
            : Array.Empty<Claim>();

        return new OfflineDataController(db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, userId.HasValue ? "Test" : null))
                }
            }
        };
    }

    [Test]
    public async Task Snapshot_Returns_Ok_For_Authenticated_User()
    {
        // Arrange
        await using var db = TestDbFactory.Create();
        db.StudyNotes.AddRange(
            new StudyNote { UserId = 1, Title = "Mine", Contents = "a" },
            new StudyNote { UserId = 2, Title = "NotMine", Contents = "b" }
        );
        await db.SaveChangesAsync();
        var controller = CreateController(db, userId: 1);

        // Act
        var result = await controller.Snapshot() as OkObjectResult;

        // Assert
        Assert.That(result, Is.Not.Null);
    }

    [Test]
    public async Task Snapshot_Returns_Unauthorized_Without_UserId()
    {
        // Arrange
        await using var db = TestDbFactory.Create();
        var controller = CreateController(db, userId: null);

        // Act
        var result = await controller.Snapshot();

        // Assert
        Assert.That(result, Is.InstanceOf<UnauthorizedResult>());
    }
}
