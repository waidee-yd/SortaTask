using NUnit.Framework;
using SortaTask.Models;
using SortaTask.Services;

namespace SortaTask.Tests;

[TestFixture]
public class HomeServiceTests
{
    [Test]
    public async Task QuickAdd_Rejects_Subject_Owned_By_Another_User()
    {
        // Arrange
        await using var db = TestDbFactory.Create();
        db.Subjects.Add(new Subject { SubjectId = 1, UserId = 2, Name = "Other User Subject" });
        await db.SaveChangesAsync();
        var service = new HomeService(db);

        // Act
        var added = await service.QuickAddAsync(userId: 1, itemType: "Task", title: "Test", subjectId: 1);

        // Assert
        Assert.That(added, Is.False);
    }

    [Test]
    public async Task QuickAdd_Creates_Inbox_Task_When_Subject_Is_Null()
    {
        // Arrange
        await using var db = TestDbFactory.Create();
        var service = new HomeService(db);

        // Act
        var added = await service.QuickAddAsync(userId: 1, itemType: "Task", title: "Review notes", subjectId: null);

        // Assert
        Assert.That(added, Is.True);
        Assert.That(db.StudyTasks.Single().IsInbox, Is.True);
    }
}
