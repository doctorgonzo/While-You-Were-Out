using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Photos hung up in frames. The owner sends one from their camera roll while they're home, and anybody who comes into
/// the house sees it. Each is a file named for its number and whose it is, and only the newest few of each player's are kept.
/// </summary>
public sealed class Frames(Accounts accounts, Houses houses, IConfiguration settings, IHostEnvironment here)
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
        var bytes = body.ToArray();
        if (!PhotoFrame.LooksLikePhoto(bytes)) return Results.BadRequest("That isn't a photo.");
        lock (_locks.GetOrAdd(who.Id, _ => new object()))
        {
            int photo;
            do photo = Random.Shared.Next(1, PhotoFrame.Highest); while (Find(photo) != null);
            string file = Path.Combine(_folder, $"{photo}-{who.Id}.jpg");
            File.WriteAllBytes(file, bytes);
            if (!houses.HangPhoto(who.Id, lot, frame, photo))
            {
                File.Delete(file);
                return Results.BadRequest("There's no frame there.");
            }
            foreach (var old in Directory.GetFiles(_folder, $"*-{who.Id}.jpg").OrderByDescending(File.GetLastWriteTimeUtc).Skip(PhotoFrame.KeptEach)) File.Delete(old);
            Terminal.Say("HOUSE", $"lot {lot}  {Terminal.Name(who)} hung up a photo");
            return Results.Ok(new { photo });
        }
    }

    IResult Show(HttpRequest request, int photo)
    {
        if (accounts.WhoIs(request) is null) return Results.Unauthorized();
        return PhotoFrame.IsPhoto(photo) && Find(photo) is { } file ? Results.File(File.ReadAllBytes(file), "image/jpeg") : Results.NotFound();
    }

    /// <summary>Their account's gone, and so are their photos.</summary>
    public void Forget(long account)
    {
        lock (_locks.GetOrAdd(account, _ => new object()))
            foreach (string photo in Directory.GetFiles(_folder, $"*-{account}.jpg")) File.Delete(photo);
        _locks.TryRemove(account, out _);
    }

    string? Find(int photo) => Directory.GetFiles(_folder, $"{photo}-*.jpg").FirstOrDefault();
}
