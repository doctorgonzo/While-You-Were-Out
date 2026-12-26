using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;
using Crews = WhileYouWereOut.Server.Crews; // not the utility crews in Rules

// The download has settings.json beside the program, and keeps everything in that folder. Run from its source, the
// server keeps its secrets outside the repository, because the repository is public. See README.md in this folder.
string beside = AppContext.BaseDirectory;
bool packaged = File.Exists(Path.Combine(beside, "settings.json"));
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = packaged ? beside : null });
string secrets = Environment.GetEnvironmentVariable("WYWO_SECRETS")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "WhileYouWereOut-secrets", "signin.json");
if (packaged) builder.Configuration.AddJsonFile(Path.Combine(beside, "settings.json"), optional: true);
else
{
    builder.Configuration.AddJsonFile(secrets, optional: true, reloadOnChange: true);
    builder.Configuration.AddJsonFile(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(secrets))!, "server.json"), optional: true);
}
builder.Configuration.AddCommandLine(args);

// The window says nothing about who anybody is unless it's asked to, and it has to be opened knowing which.
Terminal.Full = builder.Configuration["console"] == "full";
Terminal.Open();

string listen = builder.Configuration["listen"] ?? (packaged ? "http://0.0.0.0:5180" : "http://localhost:5180");
int port = Uri.TryCreate(listen.Replace("0.0.0.0", "localhost").Replace("*", "localhost").Replace("+", "localhost"), UriKind.Absolute, out var listening) ? listening.Port : 5180;
builder.Configuration["address"] ??= $"http://localhost:{port}";
builder.WebHost.UseUrls(listen);
builder.Logging.ClearProviders();
builder.Logging.AddProvider(new Terminal.Provider());
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http", LogLevel.Warning);

string databasePath = Path.GetFullPath(builder.Configuration["database"] ?? Path.Combine(builder.Environment.ContentRootPath, "data", "game.db"));
if (builder.Configuration["restore"] is { } which)
{
    var (said, worked) = Backups.Restore(databasePath, which);
    foreach (string line in said.Split('\n')) Terminal.Say(worked ? "SYS" : "ERROR", line, worked ? Shade.Loud : Shade.Fail);
    Terminal.Close();
    return worked ? 0 : 1;
}

// Held for as long as the server's up. It's how --restore knows, and what keeps a second server off the same houses.
using var claim = Backups.Claim(databasePath, TimeSpan.FromSeconds(10)); // one that's just been stopped can take a moment to let go
if (claim == null)
{
    Terminal.Say("ERROR", $"another server is already using this database: {databasePath}", Shade.Fail);
    Terminal.Say("ERROR", "close that one first, or start this one with a --database of its own", Shade.Fail);
    Terminal.Close();
    return 1;
}

// What it says about itself is kept, so that if it's ever just gone, there's something to say when and how. (Issue 117)
Terminal.Log = ServerLog.Open(Path.Combine(Path.GetDirectoryName(databasePath)!, "logs"), DateTime.Now, out string? before);
if (before != null) Terminal.Say("WARN", before, Shade.Warn);
AppDomain.CurrentDomain.UnhandledException += (_, e) => Terminal.Say("ERROR", $"crashed: {e.ExceptionObject}", Shade.Fail);
using var windowClosed = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGHUP, _ => Terminal.Say("SYS", "somebody closed the window"));

// The server the game comes from keeps everybody's crash reports. Anybody else's sends its own there, unless it's told not to.
var web = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
string? home = builder.Configuration["updatesFrom"] is { Length: > 0 } source ? source : null;
var reports = builder.Configuration["reports"]?.ToLowerInvariant() is "false" or "off" ? null : new Reports(Path.Combine(Path.GetDirectoryName(databasePath)!, "reports"), home, web);
Database database;
try
{
    Backups.BeforeUpgrade(databasePath);
    database = new Database(databasePath);
}
catch (Exception e) when (e is InvalidDataException or Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 11 or 26 })
{
    Terminal.Say("ERROR", $"the database is damaged: {databasePath}", Shade.Fail);
    Terminal.Say("ERROR", "start the server with --restore newest to put the last good backup back. What's there now is kept", Shade.Fail);
    Terminal.Close();
    return 1;
}
builder.Services.AddSingleton(database);
builder.Services.AddSingleton(new Operators(Path.Combine(Path.GetDirectoryName(databasePath)!, "operators.txt")));
builder.Services.AddSingleton(web);
string? alsoTo = builder.Configuration["backupTo"] is { Length: > 0 } also ? Path.GetFullPath(also) : null;
builder.Services.AddHostedService(_ => new Backups(database, databasePath, alsoTo));
builder.Services.AddHostedService(s => new Wiping(s.GetRequiredService<Complaints>(), databasePath, alsoTo));
builder.Services.AddSingleton<Town>();
builder.Services.AddSingleton<Accounts>();
builder.Services.AddSingleton<Doors>();
Doors.AddLimits(builder.Services);
builder.Services.AddSingleton<Premium>();
builder.Services.AddSingleton(s => new Closing(s.GetRequiredService<IHostApplicationLifetime>().StopApplication, TimeProvider.System, Closing.DelayFrom(builder.Configuration)));
builder.Services.AddSingleton(new Shout(TimeProvider.System));
builder.Services.AddSingleton<Admin>();
builder.Services.AddSingleton<SignIn>();
builder.Services.AddSingleton<Cards>();
builder.Services.AddSingleton<Money>();
builder.Services.AddSingleton<Hideouts>();
builder.Services.AddSingleton<Houses>();
builder.Services.AddSingleton<Walkers>().AddSingleton<Units>();
builder.Services.AddSingleton<Crews>().AddSingleton<Metrics>().AddSingleton<NewPlayers>().AddSingleton<Countries>().AddSingleton<Records>();
builder.Services.AddSingleton<Shops>();
builder.Services.AddSingleton<Fronts>();
builder.Services.AddSingleton<Scenes>();
builder.Services.AddSingleton<Casings>();
builder.Services.AddSingleton<Faces>();
builder.Services.AddSingleton<Robberies>();
builder.Services.AddSingleton<Walls>().AddSingleton<Pursuits>().AddSingleton<Traffic>().AddSingleton<Lockup>().AddSingleton<Evidence>().AddSingleton<Laundry>().AddSingleton<Testing>();
builder.Services.AddSingleton<WhileYouWereOut.Server.Phones>();
builder.Services.AddSingleton<Updates>();
builder.Services.AddSingleton<Frames>();
builder.Services.AddSingleton<Shots>();
builder.Services.AddSingleton(s => new BugReports(Path.Combine(Path.GetDirectoryName(databasePath)!, "bugs"), s.GetRequiredService<Accounts>()));
builder.Services.AddSingleton<Leaving>().AddSingleton<Complaints>();
builder.Services.AddHostedService(s => s.GetRequiredService<Robberies>());
// Games from 0.7.11 on take their answers zipped, which makes them about a fifth of the size.
builder.Services.AddResponseCompression(o => o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>());
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 512 * 1024); // the biggest house is well under this

var app = builder.Build();
app.Use(Terminal.Requests);
app.UseExceptionHandler(Mishaps.Handler); // before the rest, so they still get to add to the reply
app.Use(Timing.Watch); // how long it took goes out with every reply
app.Use(Mishaps.SafeHeaders);
app.Use(app.Services.GetRequiredService<Closing>().Watch); // the countdown goes out with every reply
app.Use(app.Services.GetRequiredService<Shout>().Watch); // and so does anything said to everybody
app.Use(app.Services.GetRequiredService<Accounts>().Watch); // and why somebody's been thrown out
app.Use(app.Services.GetRequiredService<Countries>().Watch); // once whoever it is has been looked up
app.UseResponseCompression();
app.UseRateLimiter();
app.Use((context, next) => app.Services.GetRequiredService<Lockup>().Watch(context, () => next(context))); // nobody does anything from a cell
var doors = app.Services.GetRequiredService<Doors>();
app.Use(doors.Watch);
doors.Map(app);
app.MapGet("/", () => Results.Redirect("/signin"));
app.Services.GetRequiredService<SignIn>().Map(app);
app.Services.GetRequiredService<Premium>().Map(app);
app.Services.GetRequiredService<Admin>().Map(app);
app.Services.GetRequiredService<Houses>().Map(app);
app.Services.GetRequiredService<Money>().Map(app);
app.Services.GetRequiredService<Casings>().Map(app);
app.Services.GetRequiredService<Cards>().Map(app);
app.Services.GetRequiredService<Robberies>().Map(app);
app.Services.GetRequiredService<Walkers>().Map(app);
app.Services.GetRequiredService<Units>().Map(app);
app.Services.GetRequiredService<Crews>().Map(app);
{
    // Crews and the street know about each other through these, so neither needs the other to be made first.
    var crews = app.Services.GetRequiredService<Crews>();
    var street = app.Services.GetRequiredService<Walkers>();
    var cash = app.Services.GetRequiredService<Money>();
    var people = app.Services.GetRequiredService<Accounts>();
    street.MatesOf = crews.MatesOf;
    street.ColorOf = crews.ColorOf;
    street.InviteFor = crews.InviteFor;
    street.PromisesOf = crews.PromisesOf;
    street.IsLoner = crews.IsLoner;
    street.PingsFor = crews.PingsFor;
    street.PaidOf = cash.PaidOf;
    street.NameOf = people.NameOf;
    crews.Parted = app.Services.GetRequiredService<Robberies>().Parted;
    crews.HasJob = app.Services.GetRequiredService<Robberies>().HasJob;
    crews.IsOnJob = members => members.Any(m => cash.IsOnJob(m));
    app.Services.GetRequiredService<Robberies>().AreCrewmates = crews.Together;
    app.Services.GetRequiredService<Robberies>().CrewOf = crews.MatesOf;
    app.Services.GetRequiredService<Robberies>().LeaderOf = crews.LeaderOf;
    app.Services.GetRequiredService<Robberies>().TakeSeat = crews.TakeSeat;
    app.Services.GetRequiredService<Robberies>().LeaveSeat = crews.GetOut;
    app.Services.GetRequiredService<Robberies>().TakeWheel = crews.TakeWheel;
    crews.Metrics = app.Services.GetRequiredService<Robberies>().Metrics = app.Services.GetRequiredService<Metrics>();
    crews.Records = app.Services.GetRequiredService<Robberies>().Records = app.Services.GetRequiredService<Records>();
    crews.LooksOf = account => WhileYouWereOut.Rules.Outfits.AtHome(people.OutfitsOf(account).Home, street.HomeLot(account) ?? -1);
    street.Inside = app.Services.GetRequiredService<Robberies>().Inside;
    app.Services.GetRequiredService<Robberies>().CrewName = account => crews.Of(account)?.Name;
    app.Services.GetRequiredService<Robberies>().CrewNumber = account => (int)(crews.Of(account)?.Id ?? 0);
}
app.Services.GetRequiredService<Walls>().Map(app);
app.Services.GetRequiredService<Pursuits>(); // which nothing asks for, but it has to be there
app.Services.GetRequiredService<Traffic>(); // the same
app.Services.GetRequiredService<Lockup>().Map(app);
app.Services.GetRequiredService<Evidence>().Map(app);
app.Services.GetRequiredService<Laundry>().Map(app);
app.Services.GetRequiredService<Testing>().Map(app);
app.Services.GetRequiredService<WhileYouWereOut.Server.Phones>().Map(app);
app.Services.GetRequiredService<Robberies>().Painted = app.Services.GetRequiredService<Walls>().News;
app.Services.GetRequiredService<Fronts>().Map(app);
app.Services.GetRequiredService<Shops>().Map(app);
app.Services.GetRequiredService<Updates>().Map(app);
app.Services.GetRequiredService<Frames>().Map(app);
app.Services.GetRequiredService<Shots>().Map(app);
app.Services.GetRequiredService<Leaving>().Map(app);
app.Services.GetRequiredService<Complaints>().Map(app);
app.Services.GetRequiredService<NewPlayers>().Map(app);
if (home == null)
{
    reports?.Map(app);
    app.Services.GetRequiredService<BugReports>().Map(app);
}

var counts = database.Run("SELECT (SELECT COUNT(*) FROM accounts), (SELECT COUNT(*) FROM houses WHERE house IS NOT NULL), (SELECT COUNT(*) FROM houses WHERE live IS NOT NULL), (SELECT COUNT(*) FROM robberies)", command =>
{
    using var row = command.ExecuteReader();
    row.Read();
    return (accounts: row.GetInt64(0), houses: row.GetInt64(1), live: row.GetInt64(2), robberies: row.GetInt64(3));
});
var town = app.Services.GetRequiredService<Town>();
app.Services.GetRequiredService<Accounts>().LockPremium = town.LockPremium;
var updates = app.Services.GetRequiredService<Updates>();
var operators = app.Services.GetRequiredService<Operators>();
// Only one the game would take: anybody told to get one that isn't signed could never play again. The tests say which.
doors.Wants = Version.TryParse(app.Configuration["testVersion"] ?? (updates.NewestIsSigned ? updates.NewestVersion : null), out var wanted) ? wanted : null;
// Says whether sign-in is set up, and never what with.
string Ready(string provider) => Town.Ready(app.Configuration, provider) ? "ready" : "not set up";
if (Updates.Mine is { } mine) Terminal.Say("SYS", $"version     {mine}");
if (packaged)
{
    Terminal.Say("SYS", $"address     on this PC         http://localhost:{port}   (play here yourself)", Shade.Loud);
    foreach (string near in Tunnel.Nearby(port)) Terminal.Say("SYS", $"            on your network    {near}", Shade.Loud);
    bool tunnel = app.Configuration["tunnel"] != "off" && Tunnel.Open(beside, Path.GetDirectoryName(databasePath)!, port,
        far => Terminal.Say("SYS", $"            ANYWHERE ELSE      {far}   (give your friends this one. It's a new one every time the server starts)", Shade.Loud),
        () => Terminal.Say("WARN", "address     the tunnel stopped, so nobody outside your network can reach the server. Starting it again in a moment, with a new address", Shade.Warn),
        app.Lifetime.ApplicationStopping);
    Terminal.Say("SYS", tunnel ? "            anywhere else      asking Cloudflare for an address..."
        : app.Configuration["tunnel"] == "off" ? $"            anywhere else      the tunnel is off. Forward port {port} on your router, and give your friends your own address"
        : $"            anywhere else      cloudflared.exe is missing from this folder, so there's no tunnel. Forward port {port} on your router, or unzip the server again");
}
else Terminal.Say("SYS", $"address     {app.Configuration["address"]}", Shade.Loud);
if (town.Name != "") Terminal.Say("SYS", $"name        {town.Name}");
Terminal.Say("SYS", $"window      {Terminal.Mode}");
Terminal.Say("SYS", $"console     {(Terminal.Full ? "full: names, addresses, and who's doing what to whom" : "anonymous: no names, no addresses, and nothing about who's doing what")}");
Terminal.Say("SYS", $"database    {databasePath}");
Terminal.Say("SYS", $"            {counts.accounts} accounts, {counts.houses} houses built, {counts.live} of them open to burglars, {counts.robberies} break-ins on tape");
Terminal.Say("SYS", $"backups     {Backups.Newest(databasePath)}");
Terminal.Say("SYS", $"reports     {reports?.Waiting ?? "off: nobody hears about it if something breaks"}");
Terminal.Say("SYS", $"sign-in     Discord {Ready("discord")}, Google {Ready("google")}, the game's own key {(town.Keys ? "ready" : "off")}");
Terminal.Say("SYS", operators.Count > 0 ? $"operators   {operators.Count}" : $"operators   nobody yet. Sign in from the game on this PC, at http://localhost:{port}, and it's you", operators.Count > 0 ? Shade.Normal : Shade.Loud);
Terminal.Say("SYS", $"premium     {(town.LockPremium ? "skins, vans, mohawks, and hats are for people who have it" : "off: everybody can wear anything")}" +
    (app.Services.GetRequiredService<Premium>().CanBuy ? ", bought on itch.io" : town.LockPremium ? ", and itch.io isn't set up, so only gifts unlock it" : ""));
Terminal.Say("SYS", $"watching    {(town.Watch ? "operators can see into every house, and players are told so" : "off: operators see the street, and no further")}");
Terminal.Say("SYS", $"rules       ${town.StartingCash:n0} to start, ${town.Paycheck:n0} a day, police take {town.Police * 100:0}% of the usual time");
Terminal.Say("SYS", $"room for    {town.MostPlayers} players at once");
Terminal.Say("SYS", town.BurglarHours == 0 ? "burglars    only real ones" : $"burglars    ours come round about every {town.BurglarHours} hours");
Terminal.Say("SYS", $"updates     {(updates.NewestVersion is { } newest ? $"players get version {newest}{(updates.NewestIsSigned ? "" : ", WHICH ISN'T SIGNED: games from 0.6.4 on will refuse it")}" : "nothing released yet")}");
Terminal.Say("SYS", $"closing     run.ps1 -Stop and -Restart warn players {app.Services.GetRequiredService<Closing>().Delay} seconds first");
Terminal.Say("SYS", $"town clock  {TownClock.Show(TownClock.HourAt(DateTime.UtcNow))}");
Terminal.Say("SYS", "say         type here and press Enter: everybody playing sees it in huge letters");
app.Services.GetRequiredService<Shout>().Listen(app.Lifetime.ApplicationStopping);
if (app.Configuration["updatesFrom"] is { Length: > 0 } from) _ = updates.KeepUp(from, app.Lifetime.ApplicationStopping);
app.Run();
Terminal.Say("SYS", $"closed after {Terminal.Uptime:d\\.hh\\:mm\\:ss}");
Terminal.Close();
return 0;
