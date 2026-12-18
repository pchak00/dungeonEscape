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

    [Theory]
    [InlineData(null, "192.0.2.2", false)]
    [InlineData("192.0.2.2", "192.0.2.3", false)]
    [InlineData("192.0.2.2", "192.0.2.2", true)]
    public async Task ForwardedHttpsRequiresTheConfiguredImmediateProxy(string? knownProxy, string peer, bool expectHsts)
    {
        await using var host = new SqliteTestHost();
        await using var production = host.WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ReverseProxy:KnownProxy"] = knownProxy })));

        HttpContext response = await production.Server.SendAsync(context =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
            context.Request.Host = new HostString("game.example");
            context.Request.Path = "/health";
            context.Request.Scheme = "http";
            context.Request.Headers["X-Forwarded-Proto"] = "https";
        });

        Assert.Equal(StatusCodes.Status200OK, response.Response.StatusCode);
        Assert.Equal(expectHsts, response.Response.Headers.ContainsKey("Strict-Transport-Security"));
    }
}
