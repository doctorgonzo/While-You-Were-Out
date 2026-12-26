using System.Collections.Concurrent;
using System.Text;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Photos hung up in frames, for anybody who comes into the house. We never take a picture: a modified game could send any picture at all.
/// What's sent is a shot this server wrote and signed when the photo was taken, and everybody's game draws it again from that. (Shots)
/// Each is a file named for its number and whose it is, and only the newest few of each player's are kept. The .jpg files from before
/// 2026-12-25 aren't shown to anybody.
/// </summary>
public sealed class Frames(Accounts accounts, Houses houses, Shots shots, IConfiguration settings, IHostEnvironment here)
{
    readonly string _folder = Path.GetFullPath(settings["frames"] ?? Path.Combine(here.ContentRootPath, "data", "frames"));
    readonly ConcurrentDictionary<long, object> _locks = new();

    public void Map(WebApplication app)
    {
        Directory.CreateDirectory(_folder);
        app.MapPost("/frame", Hang);
        app.MapGet("/frame/{photo:int}", Show);
    }

    /// <summary>The photo goes up in the frame named, in their own house, while they're in it.</summary>
    async Task<IResult> Hang(HttpRequest request, string? frame)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (string.IsNullOrEmpty(frame)) return Results.BadRequest("Which frame?");
        int lot = houses.Find(who).Lot;
        if (!houses.IsIn(who.Id, lot)) return Results.BadRequest("You have to be home for that.");
        using var body = new MemoryStream();
        await request.Body.CopyToAsync(body);
        if (shots.Open(who.Id, Encoding.UTF8.GetString(body.GetBuffer(), 0, (int)body.Length)) is not { } shot) return Results.BadRequest("That one can't be hung.");
        lock (_locks.GetOrAdd(who.Id, _ => new object()))
        {
            int photo;
            do photo = Random.Shared.Next(1, PhotoFrame.Highest); while (Find(photo) != null);
            string file = Path.Combine(_folder, $"{photo}-{who.Id}.shot");
            File.WriteAllText(file, shot);
            if (!houses.HangPhoto(who.Id, lot, frame, photo))
            {
                File.Delete(file);
                return Results.BadRequest("There's no frame there.");
            }
            foreach (var old in Directory.GetFiles(_folder, $"*-{who.Id}.shot").OrderByDescending(File.GetLastWriteTimeUtc).Skip(PhotoFrame.KeptEach)) File.Delete(old);
            Terminal.Say("HOUSE", $"lot {lot}  {Terminal.Name(who)} hung up a photo");
            return Results.Ok(new { photo });
        }
    }

    IResult Show(HttpRequest request, int photo)
    {
        if (accounts.WhoIs(request) is null) return Results.Unauthorized();
        return PhotoFrame.IsPhoto(photo) && Find(photo) is { } file ? Results.Text(File.ReadAllText(file), "application/json") : Results.NotFound();
    }

    /// <summary>Their account's gone, and so are their photos.</summary>
    public void Forget(long account)
    {
        shots.Forget(account);
        lock (_locks.GetOrAdd(account, _ => new object()))
            foreach (string kind in new[] { "shot", "jpg" })
                foreach (string photo in Directory.GetFiles(_folder, $"*-{account}.{kind}")) File.Delete(photo);
        _locks.TryRemove(account, out _);
    }

    string? Find(int photo) => Directory.GetFiles(_folder, $"{photo}-*.shot").FirstOrDefault();
}
