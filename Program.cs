using Npgsql;
using UserDirectory.Database;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("UserDirectory")
    ?? throw new InvalidOperationException("ConnectionStrings:UserDirectory is required.");

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<UserStore>();
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

var app = builder.Build();
app.UseExceptionHandler();
app.UseStaticFiles();

app.MapGet("/", () => Results.Redirect("/workspace.html"));
app.MapHealthChecks("/health");

var api = app.MapGroup("/user-directory-api/v1");
api.MapGet("/users", async (string? name, HttpContext context, UserStore store, CancellationToken ct) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return await store.ListUsers(name, ct);
});

app.Run();
