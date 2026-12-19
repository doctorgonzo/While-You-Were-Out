using System.Text.Json;
using System.Text.RegularExpressions;

namespace WhileYouWereOut.Server;

/// <summary>
/// Hands out newer versions of the game. release.ps1 puts each one in the updates folder, with latest.json to
/// say which is newest and what it should look like once downloaded.
/// </summary>
public sealed partial class Updates(IConfiguration settings, IHostEnvironment here)
{
    sealed record Latest(string Version, string Sha256, long Size);
    readonly string _folder = Path.GetFullPath(settings["updates"] ?? Path.Combine(here.ContentRootPath, "data", "updates"));

    public void Map(WebApplication app)
    {
        app.MapGet("/update", () => Newest() is { } latest ? Results.Ok(latest) : Results.NotFound());
        app.MapGet("/update/{version}", (string version, HttpContext context) =>
        {
            if (!IsVersion().IsMatch(version) || !File.Exists(Zip(version))) return Results.NotFound();
            Terminal.Say("PATCH", $"sending version {version} ({Terminal.Size(new FileInfo(Zip(version)).Length)}) to {Terminal.From(context)}", Shade.Loud);
            return Results.File(Zip(version), "application/zip", $"While You Were Out {version}.zip", enableRangeProcessing: true);
        });
    }

    public string? NewestVersion => Newest()?.Version;

    string Zip(string version) => Path.Combine(_folder, version + ".zip");

    Latest? Newest()
    {
        try
        {
            var latest = JsonSerializer.Deserialize<Latest>(File.ReadAllText(Path.Combine(_folder, "latest.json")), JsonSerializerOptions.Web);
            return latest != null && IsVersion().IsMatch(latest.Version) && File.Exists(Zip(latest.Version)) ? latest : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null; // nothing released yet
        }
    }

    [GeneratedRegex(@"\A\d{1,4}(\.\d{1,4}){1,3}\z")] private static partial Regex IsVersion();
}
