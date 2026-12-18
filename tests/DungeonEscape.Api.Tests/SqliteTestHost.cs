using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace DungeonEscape.Api.Tests;

public sealed class SqliteTestHost : WebApplicationFactory<Program>
{
    private readonly DirectoryInfo? ownedDirectory;

    public SqliteTestHost()
    {
        ownedDirectory = Directory.CreateTempSubdirectory("dungeon-api-tests-");
        ConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(ownedDirectory.FullName, "game.sqlite"),
            Pooling = false,
            DefaultTimeout = 5
        }.ToString();
    }

    internal SqliteTestHost(string connectionString) => ConnectionString = connectionString;

    internal string ConnectionString { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:DungeonEscape"] = ConnectionString }));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (ownedDirectory is not null && Directory.Exists(ownedDirectory.FullName))
        {
            ownedDirectory.Delete(recursive: true);
        }
    }
}
