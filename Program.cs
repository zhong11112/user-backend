using Npgsql;
using UserDirectory.Browser;
using UserDirectory.Database;
using UserDirectory.Excel;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("UserDirectory")
    ?? throw new InvalidOperationException("ConnectionStrings:UserDirectory is required.");

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<UserStore>();
builder.Services.AddHttpClient("browser", client =>
{
    client.BaseAddress = new Uri("http://browser:3000/");
    client.Timeout = TimeSpan.FromSeconds(70);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false });
builder.Services.AddHttpClient<ExcelAnalysisClient>(client =>
    client.Timeout = TimeSpan.FromMinutes(4));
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
api.MapPost("/excel-analysis", ExcelAnalysisEndpoint.Analyze);
api.MapPost("/browser-automation", BrowserAutomationEndpoint.Run);

app.Run();
