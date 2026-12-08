using Microsoft.EntityFrameworkCore;

namespace Dispatch.Api.Data;

/// <summary>
/// Database:Initialization in appsettings.json:
///   "Migrate"       - apply EF Core migrations on startup (default, code-first)
///   "EnsureCreated" - create schema without migrations (used by the integration tests)
///   "None"          - you created the database yourself with database/DispatchDesk.sql
/// </summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseInitializer");
        var mode = app.Configuration.GetValue<string>("Database:Initialization") ?? "Migrate";

        switch (mode)
        {
            case "Migrate":
                if (!db.Database.GetMigrations().Any())
                {
                    throw new InvalidOperationException(
                        "No EF Core migrations found. From the 'backend' folder run:\n" +
                        "  dotnet ef migrations add InitialCreate --project src/Dispatch.Api --output-dir Data/Migrations\n" +
                        "then start the API again (it applies migrations automatically), " +
                        "or set Database:Initialization to \"None\" if you created the database with database/DispatchDesk.sql.");
                }
                logger.LogInformation("Applying EF Core migrations...");
                await db.Database.MigrateAsync();
                break;

            case "EnsureCreated":
                await db.Database.EnsureCreatedAsync();
                break;

            case "None":
                break;

            default:
                throw new InvalidOperationException($"Unknown Database:Initialization value '{mode}'. Use Migrate, EnsureCreated or None.");
        }

        if (app.Configuration.GetValue("Database:SeedSampleData", true))
        {
            var seeder = scope.ServiceProvider.GetRequiredService<DbSeeder>();
            await seeder.SeedIfEmptyAsync();
        }
    }
}
