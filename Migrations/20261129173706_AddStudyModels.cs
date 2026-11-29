using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SortaTask.Migrations;

/// <inheritdoc />
public partial class _20261129173706_AddStudyModels : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Username = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                PasswordHash = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Subjects",
            columns: table => new
            {
                SubjectId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                UserId = table.Column<int>(type: "int", nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                ColorTag = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Subjects", x => x.SubjectId);
                table.ForeignKey(
                    name: "FK_Subjects_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "StudyNotes",
            columns: table => new
            {
                StudyNoteId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                UserId = table.Column<int>(type: "int", nullable: false),
                SubjectId = table.Column<int>(type: "int", nullable: true),
                Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Contents = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()"),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StudyNotes", x => x.StudyNoteId);
                table.ForeignKey(
                    name: "FK_StudyNotes_Subjects_SubjectId",
                    column: x => x.SubjectId,
                    principalTable: "Subjects",
                    principalColumn: "SubjectId",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_StudyNotes_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "StudyTasks",
            columns: table => new
            {
                StudyTaskId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                UserId = table.Column<int>(type: "int", nullable: false),
                SubjectId = table.Column<int>(type: "int", nullable: true),
                Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                DueDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Priority = table.Column<int>(type: "int", nullable: false),
                IsComplete = table.Column<bool>(type: "bit", nullable: false),
                IsInbox = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StudyTasks", x => x.StudyTaskId);
                table.ForeignKey(
                    name: "FK_StudyTasks_Subjects_SubjectId",
                    column: x => x.SubjectId,
                    principalTable: "Subjects",
                    principalColumn: "SubjectId",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_StudyTasks_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateIndex(
            name: "IX_StudyNotes_SubjectId",
            table: "StudyNotes",
            column: "SubjectId");

        migrationBuilder.CreateIndex(
            name: "IX_StudyNotes_UserId",
            table: "StudyNotes",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_StudyTasks_SubjectId",
            table: "StudyTasks",
            column: "SubjectId");

        migrationBuilder.CreateIndex(
            name: "IX_StudyTasks_UserId",
            table: "StudyTasks",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Subjects_UserId",
            table: "Subjects",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Users_Email",
            table: "Users",
            column: "Email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Users_Username",
            table: "Users",
            column: "Username",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "StudyNotes");

        migrationBuilder.DropTable(
            name: "StudyTasks");

        migrationBuilder.DropTable(
            name: "Subjects");

        migrationBuilder.DropTable(
            name: "Users");
    }
}
