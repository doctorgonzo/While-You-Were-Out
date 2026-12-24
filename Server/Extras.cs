using System.Collections.Concurrent;
using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>Whoever an operator has put out on the street to try things on. They go home by themselves after a while, in case nobody sends them.</summary>
public sealed partial class Walls
{
    const int MostExtras = 24;
    const float Sidewalk = 4.75f, Curb = 3;
    static readonly TimeSpan ExtrasStay = TimeSpan.FromMinutes(15);

    readonly ConcurrentDictionary<int, (Extra extra, DateTime until)> _extras = new();
    int _extraIds;

    public int ExtrasOut => _extras.Count;

    object ExtrasNow() => _extras.Values.Select(e => e.extra).OrderBy(e => e.Id)
        .Select(e => new { e.Id, e.What, e.Skin, kind = (int)e.Kind, dog = e.HasDog, walks = e.Walks, x = MathF.Round(e.X, 2), z = MathF.Round(e.Z, 2), yaw = MathF.Round(e.Yaw, 1) }).ToArray();

    Officer[] ExtraCops() => [.. _extras.Values.Where(e => e.extra.What == Extra.Cop).OrderBy(e => e.extra.Id).Select(e => e.extra.AsOfficer)];

    /// <summary>In front of somebody, or on the sidewalk out front if they're in a house. Null if they aren't anywhere.</summary>
    (Vector2 at, Vector2 them)? InFrontOf(long who, float ahead)
    {
        var spot = _walkers.SpotOf(who);
        bool indoors = _robberies.Inside(who) != null || spot is { how: Walkers.AtHome };
        if (indoors && Body(who) is { } body)
        {
            var (along, left) = Road.From(body.at.X, body.at.Y);
            return (Road.At(along, left < 0 ? -Sidewalk : Sidewalk), body.at);
        }
        if (spot is not { } on || on.how == Walkers.Indoors) return null;
        float turn = on.yaw * MathF.PI / 180;
        var way = new Vector2(MathF.Sin(turn), MathF.Cos(turn));
        // Nearer, if there's a building or a fence in the way.
        for (float far = ahead; far > 1; far -= 0.5f)
        {
            var at = on.at + way * far;
            bool clear = true;
            for (float t = 0.5f; t <= far && clear; t += 0.5f) clear = !IsSolid(on.at + way * t) && !IsFenced(on.at + way * (t - 0.5f), on.at + way * t);
            if (clear) return (at, on.at);
        }
        return (on.at + way, on.at);
    }

    /// <summary>Puts one out there. Null if there's nowhere to, or there are plenty already.</summary>
    public Extra? Put(long who, Extra extra, float ahead)
    {
        if (_extras.Count >= MostExtras || InFrontOf(who, ahead) is not { } spot) return null;
        int n = Interlocked.Increment(ref _extraIds);
        var at = spot.at;
        if (extra.What == Extra.Cop && extra.Kind != PatrolKind.OnFoot)
        {
            // A car's at the curb.
            var (along, left) = Road.From(at.X, at.Y);
            at = Road.At(along, left < 0 ? -Curb : Curb);
        }
        else
        {
            // Not all in the one spot.
            var way = spot.them - at;
            if (way.Length() > 0.1f)
            {
                var aside = at + Vector2.Normalize(new Vector2(way.Y, -way.X)) * (n % 3 - 1) * 1.2f;
                if (!IsSolid(aside)) at = aside;
            }
        }
        var face = spot.them - at;
        (extra.Id, extra.X, extra.Z, extra.Yaw) = (Extra.FirstId + n, at.X, at.Y, (MathF.Atan2(face.X, face.Y) * 180 / MathF.PI + 360) % 360);
        _extras[extra.Id] = (extra, DateTime.UtcNow + ExtrasStay);
        _robberies.Extras = ExtraCops();
        return extra;
    }

    /// <summary>One of them goes after somebody on foot, as if they'd seen them painting.</summary>
    public void SendAfter(Extra cop, long who)
    {
        lock (_chases) _chases.Send(cop.AsOfficer, who);
    }

    /// <summary>Everybody who was put out there goes, and any cop on the street who's after this one gives up.</summary>
    public void SendAway(long who)
    {
        _extras.Clear();
        _dumps.TryRemove(who, out _);
        _robberies.Extras = [];
        lock (_chases) _chases.CallOff(who, Extra.Is);
    }

    void ExtrasGoHome()
    {
        if (_extras.IsEmpty) return;
        var now = DateTime.UtcNow;
        var done = _extras.Where(e => e.Value.until < now).Select(e => e.Key).ToHashSet();
        if (done.Count == 0) return;
        foreach (int id in done) _extras.TryRemove(id, out _);
        _robberies.Extras = ExtraCops();
        lock (_chases) _chases.CallOff(0, done.Contains);
    }
}
