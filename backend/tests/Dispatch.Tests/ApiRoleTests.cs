using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dispatch.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Dispatch.Tests;

/// <summary>Runs the real API in memory (SQLite instead of SQL Server) to prove role-based access and HTTP error codes.</summary>
public sealed class DispatchApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public DispatchApiFactory() => _connection.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Initialization"] = "EnsureCreated",
            ["Database:SeedSampleData"] = "true"
        }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<DispatchDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<DispatchDbContext>>();
            services.AddDbContext<DispatchDbContext>(o => o.UseSqlite(_connection));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}

public class ApiRoleTests(DispatchApiFactory factory) : IClassFixture<DispatchApiFactory>
{
    private async Task<HttpClient> ClientAs(string role)
    {
        var anonymous = factory.CreateClient();
        var users = await anonymous.GetFromJsonAsync<JsonElement>("/api/users");
        var id = users.EnumerateArray().First(u => u.GetProperty("role").GetString() == role).GetProperty("id").GetInt32();

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", id.ToString());
        return client;
    }

    private static async Task<string?> ErrorCode(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private static async Task<JsonElement> FirstAvailableDriver(HttpClient client)
    {
        var drivers = await client.GetFromJsonAsync<JsonElement>("/api/drivers");
        return drivers.EnumerateArray().First(d => d.GetProperty("availability").GetString() == "Available");
    }

    private static async Task<JsonElement> CreateDelivery(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/deliveries", new
        {
            destination = "House 1, Street 2, G-11, Islamabad",
            promisedAt = DateTimeOffset.UtcNow.AddHours(2)
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Request_without_a_user_is_rejected_with_401()
    {
        var response = await factory.CreateClient().GetAsync("/api/deliveries");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Support_can_read_the_board_but_cannot_assign()
    {
        var support = await ClientAs("Support");

        var board = await support.GetAsync("/api/deliveries");
        var assign = await support.PostAsJsonAsync("/api/deliveries/1/assign", new { driverId = 1, expectedVersion = 0 });

        Assert.Equal(HttpStatusCode.OK, board.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, assign.StatusCode);
        Assert.Equal("FORBIDDEN_FOR_ROLE", await ErrorCode(assign));
    }

    [Fact]
    public async Task Dispatcher_cannot_change_driver_availability_but_supervisor_can()
    {
        var dispatcher = await ClientAs("Dispatcher");
        var supervisor = await ClientAs("Supervisor");
        var drivers = await supervisor.GetFromJsonAsync<JsonElement>("/api/drivers");
        var fahad = drivers.EnumerateArray().First(d => d.GetProperty("availability").GetString() == "Unavailable");
        var body = new { availability = "Available", expectedVersion = fahad.GetProperty("version").GetInt32() };
        var url = $"/api/drivers/{fahad.GetProperty("id").GetInt32()}/availability";

        var asDispatcher = await dispatcher.PutAsJsonAsync(url, body);
        var asSupervisor = await supervisor.PutAsJsonAsync(url, body);

        Assert.Equal(HttpStatusCode.Forbidden, asDispatcher.StatusCode);
        Assert.Equal(HttpStatusCode.OK, asSupervisor.StatusCode);
    }

    [Fact]
    public async Task Invalid_create_request_returns_400_with_field_errors()
    {
        var dispatcher = await ClientAs("Dispatcher");

        var response = await dispatcher.PostAsJsonAsync("/api/deliveries", new { destination = "abc" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var fields = body.GetProperty("errors").EnumerateObject().Select(p => p.Name.ToLowerInvariant()).ToList();
        Assert.Contains("promisedat", fields);
        Assert.Contains("destination", fields);
    }

    [Fact]
    public async Task Assigning_an_unavailable_driver_returns_422()
    {
        var dispatcher = await ClientAs("Dispatcher");
        var delivery = await CreateDelivery(dispatcher);
        var drivers = await dispatcher.GetFromJsonAsync<JsonElement>("/api/drivers");
        var usman = drivers.EnumerateArray().First(d => d.GetProperty("name").GetString() == "Usman Tariq");

        var response = await dispatcher.PostAsJsonAsync($"/api/deliveries/{delivery.GetProperty("id").GetInt32()}/assign",
            new { driverId = usman.GetProperty("id").GetInt32(), expectedVersion = 0 });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("DRIVER_UNAVAILABLE", await ErrorCode(response));
    }

    [Fact]
    public async Task Full_flow_assign_start_then_driver_change_is_locked_for_dispatcher()
    {
        var dispatcher = await ClientAs("Dispatcher");
        var delivery = await CreateDelivery(dispatcher);
        var id = delivery.GetProperty("id").GetInt32();
        var driver = await FirstAvailableDriver(dispatcher);

        var assigned = await dispatcher.PostAsJsonAsync($"/api/deliveries/{id}/assign",
            new { driverId = driver.GetProperty("id").GetInt32(), expectedVersion = 0 });
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var assignedBody = await assigned.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Assigned", assignedBody.GetProperty("status").GetString());

        var started = await dispatcher.PostAsJsonAsync($"/api/deliveries/{id}/status",
            new { status = "InTransit", expectedVersion = assignedBody.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedBody = await started.Content.ReadFromJsonAsync<JsonElement>();

        var other = (await dispatcher.GetFromJsonAsync<JsonElement>("/api/drivers")).EnumerateArray()
            .First(d => d.GetProperty("availability").GetString() == "Available"
                        && d.GetProperty("id").GetInt32() != driver.GetProperty("id").GetInt32());
        var reassign = await dispatcher.PostAsJsonAsync($"/api/deliveries/{id}/assign", new
        {
            driverId = other.GetProperty("id").GetInt32(),
            reason = "Driver called in sick",
            expectedVersion = startedBody.GetProperty("version").GetInt32()
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reassign.StatusCode);
        Assert.Equal("DELIVERY_IN_TRANSIT_LOCKED", await ErrorCode(reassign));

        var history = await dispatcher.GetFromJsonAsync<JsonElement>($"/api/deliveries/{id}/history");
        Assert.Equal(3, history.GetArrayLength()); // Created, Assigned, StatusChanged
    }
}
