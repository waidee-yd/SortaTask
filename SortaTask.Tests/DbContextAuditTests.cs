using NUnit.Framework;
using SortaTask.Models;

namespace SortaTask.Tests;

[TestFixture]
public class DbContextAuditTests
{
    [Test]
    public async Task SaveChangesAsync_Refreshes_StudyNote_UpdatedAt()
    {
        // Arrange
        await using var db = TestDbFactory.Create();
        var oldTime = DateTimeOffset.UtcNow.AddHours(-2);
        var note = new StudyNote
        {
            UserId = 1,
            Title = "Notes",
            Contents = "v1",
            CreatedAt = oldTime,
            UpdatedAt = oldTime
        };
        db.StudyNotes.Add(note);
        await db.SaveChangesAsync();

        note.Contents = "v2";

        // Act
        await db.SaveChangesAsync();

        // Assert
        Assert.That(note.UpdatedAt, Is.GreaterThan(oldTime));
    }
}
