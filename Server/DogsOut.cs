using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Left alone, a dog goes by the town's clock, so every game has it in the same place without being told. When it's stopped for somebody, or
/// it's with whoever lives there, one game has it, and everybody else on the street is told where it is.
/// </summary>
public sealed partial class Walkers
{
    /// <summary>Filled in by Robberies: the dogs in houses with a burglar in them. Those are the server's own.</summary>
    public Func<IEnumerable<(int lot, EntityState dog)>> DogsOnJobs = () => [];

    /// <summary>Filled in by Walls: the house everybody sees on a lot, or null.</summary>
    public Func<int, HouseLayout?> LayoutOn = _ => null;

    const float DogsHolder = 45; // meters from the lot. Farther off than that, it's somebody else's to say
    static readonly TimeSpan DogLasts = TimeSpan.FromSeconds(1.5);

    sealed record DogOut(long Holder, int Rank, EntityState Dog, DateTime At);
    readonly ConcurrentDictionary<int, DogOut> _dogsOut = new();

    sealed class DogSight(HouseLayout house)
    {
        readonly HashSet<Tile> _seen = Outside.FloorSeen(house), _enclosed = house.Enclosed();
        public bool Sees(Vector3 at) => Tile.At(at) is var t && (_seen.Contains(t) || !_enclosed.Contains(t));
    }
    readonly ConditionalWeakTable<HouseLayout, DogSight> _dogSights = [];

    /// <summary>
    /// What somebody's game says about a dog. Whoever lives there comes first, then a crewmate who's in there, and then anybody by the yard,
    /// and it stays with the first of those for as long as they've got something to say about it.
    /// </summary>
    void KeepDog(long account, Spot said, int? home, bool isGuest)
    {
        int lot = said.How == AtHome && home is { } theirs ? theirs : said.How == OnFoot ? said.Yard - 1 : -1;
        if (lot < 0 || !BreakIn.TryReadDog(said.Dog, out _, out _, out var dog) || !DogOutside.CouldBe(dog.Position)) return;
        if (said.How == OnFoot && Vector2.Distance(Road.Lot(lot).at, said.At) > DogsHolder || LayoutOn(lot)?.DogHome == null) return;
        var now = DateTime.UtcNow;
        var word = new DogOut(account, said.How == OnFoot ? 0 : isGuest ? 1 : 2, dog, now);
        _dogsOut.AddOrUpdate(lot, word, (_, had) => had.Holder == account || had.Rank < word.Rank || now - had.At > DogLasts ? word : had);
    }

    /// <summary>For /street/here: every dog near them that isn't where the clock has it. Hidden is somewhere nobody outside could see.</summary>
    object[] DogsNear(long account, Vector2 here)
    {
        var now = DateTime.UtcNow;
        var dogs = new Dictionary<int, EntityState>();
        foreach (var (lot, dog) in DogsOnJobs()) dogs[lot] = dog;
        foreach (var (lot, held) in _dogsOut)
        {
            if (now - held.At > DogLasts) _dogsOut.TryRemove(KeyValuePair.Create(lot, held));
            else if (held.Holder != account) dogs.TryAdd(lot, held.Dog);
        }
        var near = new List<object>();
        foreach (var (lot, dog) in dogs)
        {
            if (Vector2.Distance(Road.Lot(lot).at, here) > FarthestSeen + HouseLayout.LotSize || LayoutOn(lot) is not { } house) continue;
            near.Add(_dogSights.GetValue(house, h => new DogSight(h)).Sees(dog.Position)
                ? new { lot, hidden = false, x = Cm(dog.Position.X), y = Cm(dog.Position.Y), z = Cm(dog.Position.Z), yaw = Turn(dog.Yaw), state = dog.State & 15 }
                : new { lot, hidden = true, x = 0f, y = 0f, z = 0f, yaw = 0f, state = 0 });
        }
        return [.. near];
    }
}
