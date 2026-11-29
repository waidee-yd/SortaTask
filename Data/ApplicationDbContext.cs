using SortaTask.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace SortaTask.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {

        }

        public DbSet<User> Users => Set<User>();
        public DbSet<Subject> Subjects => Set<Subject>();
        public DbSet<StudyTask> StudyTasks => Set<StudyTask>();
        public DbSet<StudyNote> StudyNotes => Set<StudyNote>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<User>()
                .HasIndex(user => user.Username)
                .IsUnique();

            modelBuilder.Entity<User>()
                .HasIndex(user => user.Email)
                .IsUnique();

            modelBuilder.Entity<User>()
                .HasMany(user => user.Subjects)
                .WithOne(subject => subject.User)
                .HasForeignKey(subject => subject.UserId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<User>()
                .HasMany(user => user.StudyTasks)
                .WithOne(studyTask => studyTask.User)
                .HasForeignKey(studyTask => studyTask.UserId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<User>()
                .HasMany(user => user.StudyNotes)
                .WithOne(studyNote => studyNote.User)
                .HasForeignKey(studyNote => studyNote.UserId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<Subject>()
                .HasMany(subject => subject.StudyTasks)
                .WithOne(studyTask => studyTask.Subject)
                .HasForeignKey(studyTask => studyTask.SubjectId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Subject>()
                .HasMany(subject => subject.StudyNotes)
                .WithOne(studyNote => studyNote.Subject)
                .HasForeignKey(studyNote => studyNote.SubjectId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<StudyTask>()
                .Property(studyTask => studyTask.CreatedAt)
                .HasDefaultValueSql("SYSDATETIMEOFFSET()");

            modelBuilder.Entity<StudyNote>()
                .Property(studyNote => studyNote.CreatedAt)
                .HasDefaultValueSql("SYSDATETIMEOFFSET()");

            modelBuilder.Entity<StudyNote>()
                .Property(studyNote => studyNote.UpdatedAt)
                .HasDefaultValueSql("SYSDATETIMEOFFSET()");
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            RefreshStudyNoteUpdatedAt();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(
            bool acceptAllChangesOnSuccess,
            CancellationToken cancellationToken = default)
        {
            RefreshStudyNoteUpdatedAt();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void RefreshStudyNoteUpdatedAt()
        {
            var updatedAt = DateTimeOffset.UtcNow;
            foreach (EntityEntry<StudyNote> entry in ChangeTracker.Entries<StudyNote>())
            {
                if (entry.State == EntityState.Modified)
                {
                    entry.Entity.UpdatedAt = updatedAt;
                }
            }
        }
    }
}
