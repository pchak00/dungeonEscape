using Microsoft.EntityFrameworkCore;

namespace DungeonEscape.Api.Persistence;

internal sealed class GameDbContext(DbContextOptions<GameDbContext> options) : DbContext(options)
{
    public DbSet<GameSessionRow> GameSessions => Set<GameSessionRow>();
    public DbSet<CompletedRunRow> CompletedRuns => Set<CompletedRunRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var sessions = modelBuilder.Entity<GameSessionRow>();
        sessions.HasKey(session => session.Id);
        sessions.Property(session => session.Id).ValueGeneratedNever();
        sessions.Property(session => session.TokenHash).HasMaxLength(64);
        sessions.HasIndex(session => session.TokenHash).IsUnique();
        sessions.HasIndex(session => session.LastAccessedUtc);
        sessions.Property(session => session.Revision).IsConcurrencyToken();

        var runs = modelBuilder.Entity<CompletedRunRow>();
        runs.HasKey(run => run.RunId);
        runs.Property(run => run.RunId).ValueGeneratedNever();
        runs.Property(run => run.PlayerName).HasMaxLength(40);
        runs.HasIndex(run => new { run.SessionId, run.CompletedUtc });
        runs.HasIndex(run => new { run.Ranked, run.Difficulty, run.Seed });
        runs.HasIndex(run => new { run.Ranked, run.Score, run.TurnCount, run.CompletedUtc, run.RunId })
            .IsDescending(false, true, false, false, false);
    }
}
