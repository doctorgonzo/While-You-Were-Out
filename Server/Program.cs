using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;

Terminal.Open();
var builder = WebApplication.CreateBuilder(args);

// Kept outside the repository, because this repository is public. See README.md in this folder.
string secrets = Environment.GetEnvironmentVariable("WYWO_SECRETS")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "WhileYouWereOut-secrets", "signin.json");
builder.Configuration.AddJsonFile(secrets, optional: true, reloadOnChange: true);
builder.Configuration.AddJsonFile(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(secrets))!, "server.json"), optional: true);
builder.Configuration.AddCommandLine(args);
builder.Configuration["address"] ??= "http://localhost:5180";
builder.WebHost.UseUrls(builder.Configuration["listen"] ?? "http://localhost:5180");
builder.Logging.ClearProviders();
builder.Logging.AddProvider(new Terminal.Provider());
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http", LogLevel.Warning);

string databasePath = Path.GetFullPath(builder.Configuration["database"] ?? Path.Combine(builder.Environment.ContentRootPath, "data", "game.db"));
var database = new Database(databasePath);
builder.Services.AddSingleton(database);
builder.Services.AddSingleton(new Operators(Path.Combine(Path.GetDirectoryName(databasePath)!, "operators.txt")));
builder.Services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
builder.Services.AddSingleton<Accounts>();
builder.Services.AddSingleton<SignIn>();
builder.Services.AddSingleton<Cards>();
builder.Services.AddSingleton<Money>();
builder.Services.AddSingleton<Houses>();
builder.Services.AddSingleton<Walkers>();
builder.Services.AddSingleton<Fronts>();
builder.Services.AddSingleton<Casings>();
builder.Services.AddSingleton<Robberies>();
builder.Services.AddSingleton<Updates>();
builder.Services.AddHostedService(s => s.GetRequiredService<Robberies>());
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 512 * 1024); // the biggest house is well under this

var app = builder.Build();
app.Use(Terminal.Requests);
app.Use((context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    return next();
});
app.MapGet("/", () => Results.Redirect("/signin"));
app.Services.GetRequiredService<SignIn>().Map(app);
app.Services.GetRequiredService<Houses>().Map(app);
app.Services.GetRequiredService<Money>().Map(app);
app.Services.GetRequiredService<Casings>().Map(app);
app.Services.GetRequiredService<Cards>().Map(app);
app.Services.GetRequiredService<Robberies>().Map(app);
app.Services.GetRequiredService<Walkers>().Map(app);
app.Services.GetRequiredService<Fronts>().Map(app);
app.Services.GetRequiredService<Updates>().Map(app);

var counts = database.Run("SELECT (SELECT COUNT(*) FROM accounts), (SELECT COUNT(*) FROM houses WHERE house IS NOT NULL), (SELECT COUNT(*) FROM houses WHERE live IS NOT NULL), (SELECT COUNT(*) FROM robberies)", command =>
{
    using var row = command.ExecuteReader();
    row.Read();
    return (accounts: row.GetInt64(0), houses: row.GetInt64(1), live: row.GetInt64(2), robberies: row.GetInt64(3));
});
// Says whether sign-in is set up, and never what with.
string Ready(string provider) => string.IsNullOrWhiteSpace(app.Configuration[provider + ":clientId"]) || string.IsNullOrWhiteSpace(app.Configuration[provider + ":clientSecret"]) ? "not set up" : "ready";
Terminal.Say("SYS", $"address     {app.Configuration["address"]}", Shade.Loud);
Terminal.Say("SYS", $"window      {Terminal.Mode}");
Terminal.Say("SYS", $"database    {databasePath}");
Terminal.Say("SYS", $"            {counts.accounts} accounts, {counts.houses} houses built, {counts.live} of them open to burglars, {counts.robberies} break-ins on tape");
Terminal.Say("SYS", $"sign-in     Discord {Ready("discord")}, Google {Ready("google")}");
Terminal.Say("SYS", $"operators   {app.Services.GetRequiredService<Operators>().Count}");
Terminal.Say("SYS", $"updates     {(app.Services.GetRequiredService<Updates>().NewestVersion is { } newest ? "players get version " + newest : "nothing released yet")}");
Terminal.Say("SYS", $"town clock  {TownClock.Show(TownClock.HourAt(DateTime.UtcNow))}");
app.Run();
Terminal.Say("SYS", $"closed after {Terminal.Uptime:d\\.hh\\:mm\\:ss}");
Terminal.Close();
