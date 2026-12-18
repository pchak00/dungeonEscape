using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace DungeonEscape.Api.Tests;

public sealed class ProductionConfigurationTests
{
    [Theory]
    [InlineData(null, HttpStatusCode.NotFound)]
    [InlineData("true", HttpStatusCode.OK)]
    public async Task ProductionOpenApiRequiresAnExplicitOptIn(string? enabled, HttpStatusCode status)
    {
        await using var host = new SqliteTestHost();
        await using var production = host.WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["OpenApi:Enabled"] = enabled })));
        using HttpClient client = production.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(status, response.StatusCode);
    }

}
