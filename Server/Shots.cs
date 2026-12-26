using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// What a photo's drawn from when it's hung in a frame. Nobody's game ever sends us a picture. It says where the camera was, and we write
/// down what was in front of it: the houses as they look from the street, who was there, and when. It's signed, so it can't be changed, and
/// it goes back to whoever took it, to keep with the photo. Everybody else's game draws the picture again from that.
/// </summary>
public sealed class Shots(Database database, Accounts accounts, Houses houses, Walkers walkers)
{
    const float FarthestHouse = 75, FarthestPerson = 60, Half = 28; // meters, and degrees to either side of the middle of the picture
    const int MostHouses = 4;
    static readonly TimeSpan Between = TimeSpan.FromSeconds(0.5);

    readonly ConcurrentDictionary<long, DateTime> _last = new();
    byte[]? _key;

    /// <summary>Where the camera was: along the street, up, and to the left of the middle, like everybody on it. (Walkers.Spot)</summary>
    public sealed record Camera(float X, float Y, float Z, float Yaw, float Pitch, bool Flash)
    {
        public bool IsSensible => float.IsFinite(X) && Math.Abs(X) < 1e6f && Math.Abs(Y) < 30 && Math.Abs(Z) < 100 && float.IsFinite(Yaw) && Math.Abs(Yaw) < 1e4f && Math.Abs(Pitch) <= 90;
    }

    public void Map(WebApplication app) => app.MapPost("/shot", Take);

    IResult Take(HttpRequest request, Camera given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!given.IsSensible) return Results.BadRequest("That's nowhere.");
        var now = DateTime.UtcNow;
        if (_last.TryGetValue(who.Id, out var last) && now - last < Between) return Results.BadRequest("Let it wind on first.");
        _last[who.Id] = now;
        var eye = Road.At(given.X, given.Z);
        if (!walkers.IsCameraAt(who.Id, eye)) return Results.BadRequest("You're not there.");
        string shot = JsonSerializer.Serialize(new
        {
            at = new DateTimeOffset(Town.Now).ToUnixTimeMilliseconds(), hour = Town.Hour, x = given.X, y = given.Y, z = given.Z, yaw = given.Yaw, pitch = given.Pitch, flash = given.Flash,
            houses = InView(eye, given.Yaw).Select(lot => new { lot, house = houses.SeenFromStreet(lot) }).Where(h => h.house != null).Select(h => new { h.lot, house = Plain(h.house!) }).ToArray(),
            people = walkers.InShot(who.Id, eye, FarthestPerson),
        });
        return Results.Text(Sign(who.Id, shot) + "\n" + shot);
    }

    /// <summary>The nearest few houses that could be in the picture.</summary>
    IEnumerable<int> InView(Vector2 eye, float yaw)
    {
        var found = new List<(float away, int lot)>();
        for (int lot = 0; lot < houses.PerSide() * 2; lot++)
        {
            var (corner, turned) = Road.Lot(lot);
            const float half = HouseLayout.LotSize / 2f;
            var (sin, cos) = MathF.SinCos(turned * MathF.PI / 180);
            var to = corner + new Vector2(half * cos + half * sin, half * cos - half * sin) - eye; // the middle of it
            float away = to.Length();
            if (away > FarthestHouse) continue;
            float off = MathF.Abs(MathF.IEEERemainder(MathF.Atan2(to.X, to.Y) * 180 / MathF.PI - yaw, 360)), wide = away <= half * 1.5f ? 180 : MathF.Asin(half * 1.42f / away) * 180 / MathF.PI;
            if (off < Half + wide) found.Add((away, lot));
        }
        return found.OrderBy(f => f.away).Take(MostHouses).Select(f => f.lot);
    }

    /// <summary>Without the photos in its own frames, or a photo of a photo of a house would never be done.</summary>
    static string Plain(HouseLayout house)
    {
        foreach (var thing in house.Furniture)
            if (thing.Id == Catalog.Frame) thing.Left = null;
        return HouseFile.Write(house);
    }

    /// <summary>What's in one we signed for this account, or null if it isn't one of theirs or somebody's changed it.</summary>
    public string? Open(long account, string text)
    {
        int end = text.IndexOf('\n');
        if (end < 0) return null;
        string shot = text[(end + 1)..];
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(account, shot)), Encoding.UTF8.GetBytes(text[..end])) ? shot : null;
    }

    string Sign(long account, string shot) => Convert.ToHexStringLower(HMACSHA256.HashData(Key(), Encoding.UTF8.GetBytes($"{account}\n{shot}")));

    /// <summary>Made up the first time it's needed, and kept with everything else, so a photo's still good after a restart.</summary>
    byte[] Key()
    {
        if (_key != null) return _key;
        lock (database.Changing)
        {
            database.Run("CREATE TABLE IF NOT EXISTS shot_key (one INTEGER PRIMARY KEY CHECK (one = 1), key BLOB NOT NULL)", c => c.ExecuteNonQuery());
            database.Run("INSERT OR IGNORE INTO shot_key VALUES (1, $key)", c => c.ExecuteNonQuery(), ("$key", RandomNumberGenerator.GetBytes(32)));
            return _key = database.Run("SELECT key FROM shot_key", c => (byte[])c.ExecuteScalar()!);
        }
    }

    public void Forget(long account) => _last.TryRemove(account, out _);
}
