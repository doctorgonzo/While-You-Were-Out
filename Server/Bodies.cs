using System.Collections.Concurrent;
using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Whoever's died on a job stays where they fell until they wake up, so nobody sees them vanish. They're awake once their game says they're anywhere
/// but on a job. It's never written down: after a restart, nobody's lying around. Off unless the settings say bodiesStay, until the game can show
/// them. (docs/plan-seamless.md, step 4)
/// </summary>
public sealed partial class Walkers
{
    /// <summary>Somebody whose game has gone quiet isn't waking up, so theirs is only there this long after it was last heard from.</summary>
    static readonly TimeSpan BodyWaits = TimeSpan.FromMinutes(1);

    /// <summary>On a lot, in the lot's own space, on the floor.</summary>
    sealed class Fallen(int key, int lot, Vector3 at, float yaw, string outfit)
    {
        public readonly int Key = key, Lot = lot;
        public readonly Vector3 At = at;
        public readonly float Yaw = (yaw + Road.Lot(lot).yaw) % 360;
        public readonly string Outfit = outfit;
        public readonly DateTime Fell = DateTime.UtcNow;
        public readonly Vector2 OnMap = Road.OutOfLot(lot, at.X, at.Z);
        public DateTime Heard = DateTime.UtcNow;
    }

    readonly ConcurrentDictionary<long, Fallen> _fallen = new();

    /// <summary>They've died on a job. Nobody's ever got more than the one.</summary>
    public void Fell(long account, int lot, Vector3 at, float yaw, string outfit) => _fallen[account] = new Fallen(KeyOf(account), lot, at, yaw, outfit);

    /// <summary>Their game's said where they are, before anything's made of it: a seat in the crew's van would have them awake in there.</summary>
    void MindBody(long account, string? how)
    {
        if (!_fallen.TryGetValue(account, out var body)) return;
        if (how != Indoors || Inside(account) != null) _fallen.TryRemove(KeyValuePair.Create(account, body));
        else body.Heard = DateTime.UtcNow;
    }

    /// <summary>Everybody lying near enough to see, or in the house they're in. Nobody's told about their own. Null if there aren't any.</summary>
    object? BodiesNear(long account, Vector2 here, int? within)
    {
        if (_fallen.IsEmpty) return null;
        var now = DateTime.UtcNow;
        foreach (var gone in _fallen)
            if (now - gone.Value.Heard > BodyWaits) _fallen.TryRemove(gone);
        var near = _fallen.Where(f => f.Key != account && (f.Value.Lot == within || Vector2.Distance(f.Value.OnMap, here) <= FarthestSeen)).Select(f => f.Value)
            .OrderBy(b => b.Lot == within ? 0 : Vector2.Distance(b.OnMap, here)).Take(MostSeen).Select(b =>
            {
                var (along, left) = Road.From(b.OnMap.X, b.OnMap.Y);
                return new { key = b.Key, job = b.Lot + 1, x = Cm(along), y = Cm(b.At.Y), z = Cm(left), yaw = Turn(b.Yaw), outfit = b.Outfit, so = MathF.Round((float)(now - b.Fell).TotalSeconds, 1) };
            }).ToArray();
        return near.Length == 0 ? null : near;
    }
}
