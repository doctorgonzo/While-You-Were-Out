using WhileYouWereOut.Server;

var builder = WebApplication.CreateBuilder(args);

// Kept outside the repository, because this repository is public. See README.md in this folder.
string secrets = Environment.GetEnvironmentVariable("WYWO_SECRETS")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "WhileYouWereOut-secrets", "signin.json");
builder.Configuration.AddJsonFile(secrets, optional: true, reloadOnChange: true);
builder.Configuration["address"] ??= "http://localhost:5180";
builder.WebHost.UseUrls(builder.Configuration["listen"] ?? "http://localhost:5180");
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http", LogLevel.Warning);

builder.Services.AddSingleton(new Database(builder.Configuration["database"] ?? Path.Combine(builder.Environment.ContentRootPath, "data", "game.db")));
builder.Services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
builder.Services.AddSingleton<Accounts>();
builder.Services.AddSingleton<SignIn>();
builder.Services.AddSingleton<Houses>();
builder.Services.AddSingleton<Robberies>();
builder.Services.AddHostedService(s => s.GetRequiredService<Robberies>());
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 512 * 1024); // the biggest house is well under this

var app = builder.Build();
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
app.Services.GetRequiredService<Robberies>().Map(app);
app.Run();
