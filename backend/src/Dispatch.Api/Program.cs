using System.Text.Json.Serialization;
using Dispatch.Api.Application;
using Dispatch.Api.Auth;
using Dispatch.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------- API + validation
builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

// ---------------------------------------------------------------- data (EF Core code-first, SQL Server)
builder.Services.AddDbContext<DispatchDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DispatchDb")));
builder.Services.AddScoped<DbSeeder>();

// ---------------------------------------------------------------- application
builder.Services.Configure<DispatchOptions>(builder.Configuration.GetSection("Dispatch"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<DispatchService>();

// ---------------------------------------------------------------- role-based access
builder.Services
    .AddAuthentication(DemoUserAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DemoUserAuthenticationHandler>(DemoUserAuthenticationHandler.SchemeName, _ => { });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.CanDispatch, p => p.RequireRole(Policies.DispatchRoles))
    .AddPolicy(Policies.SupervisorOnly, p => p.RequireRole(nameof(Dispatch.Api.Domain.UserRole.Supervisor)))
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Only needed if the Angular app calls the API directly instead of through the dev-server proxy.
builder.Services.AddCors(o => o.AddPolicy("Angular", p => p
    .WithOrigins("http://localhost:4200")
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous(); // http://localhost:5080/openapi/v1.json
}

app.UseCors("Angular");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await DatabaseInitializer.InitializeAsync(app);

app.Run();

// Makes Program visible to WebApplicationFactory in the integration tests.
public partial class Program { }
