using Microsoft.EntityFrameworkCore;

namespace DungeonEscape.Api.Persistence;

internal static class DatabaseSetup
{
    internal static void AddGameDatabase(this WebApplicationBuilder builder)
    {
        builder.Services.AddDbContextFactory<GameDbContext>((services, options) =>
        {
            IConfiguration configuration = services.GetRequiredService<IConfiguration>();
            IWebHostEnvironment environment = services.GetRequiredService<IWebHostEnvironment>();
            string connectionString = configuration.GetConnectionString("DungeonEscape")
                ?? new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                {
                    DataSource = Path.Combine(environment.ContentRootPath, "dungeon-escape.sqlite"),
                    DefaultTimeout = 5
                }.ToString();
            options.UseSqlite(connectionString);
        });
    }

    internal static async Task MigrateGameDatabaseAsync(this WebApplication app)
    {
        var factory = app.Services.GetRequiredService<IDbContextFactory<GameDbContext>>();
        await using GameDbContext database = await factory.CreateDbContextAsync();
        await database.Database.MigrateAsync();
        await database.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL");
    }
}
