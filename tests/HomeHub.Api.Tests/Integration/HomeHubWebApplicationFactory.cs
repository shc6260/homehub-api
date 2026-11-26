using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace HomeHub.Api.Tests.Integration;

public sealed class HomeHubWebApplicationFactory : WebApplicationFactory<Program>
{
    public HomeHubWebApplicationFactory()
    {
        UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets<Program>()
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("HomeHub");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Configure ConnectionStrings:HomeHub in API User Secrets or the environment.");

        if (new NpgsqlConnectionStringBuilder(connectionString).Database != "homehub_db")
            throw new InvalidOperationException("The integration tests require the development database homehub_db.");

        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:HomeHub"] = connectionString
            }));
    }
}
