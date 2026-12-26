using System.Collections.Concurrent;
using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Ways through the jail that somebody would really run, for acting out escapes and raids.</summary>
static class JailRuns
{
    public static Vector2 On(float x, float z) => Jail.Building.Middle + new Vector2(x, z);
    public static readonly Vector2 Van = Road.At(Jail.VanAlong, Jail.VanLeft) + new Vector2(0, 1.6f), InLobby = On(0, -22), OutFront = On(0, -34.4f);

    // The towers on the corners are in the way of anybody going around outside.
    public static readonly Vector2[] ByLobby = [InLobby, OutFront, Van], ByWest = [On(-42.9f, -18.5f), On(-45.2f, -18.5f), On(-49.5f, -31), On(-49.2f, -38.5f), Van], ByEast = [On(42.9f, -18.5f), On(45.2f, -18.5f), On(49.5f, -31), On(49.2f, -38.5f), Van];
    public static Vector2[] BySide(int cell) => cell < Jail.Cells / 2 ? ByWest : ByEast;

    const float Apart = 0.05f;
    static bool Solid(Vector2 p) => Jail.IsSolid(p, -1, ByHand);

    /// <summary>The ones that open without any tools.</summary>
    const int ByHand = Jail.LobbyGate | Jail.SideDoors | Jail.TruckGate | Jail.Dock;
    static readonly ConcurrentDictionary<string, List<Vector2>> Known = new();

    /// <summary>From one of these to the next, a twentieth of a meter at a time, with every gate on the way open.</summary>
    public static List<Vector2> Path(params Vector2[] by) => Known.GetOrAdd(string.Join(" ", by), _ =>
    {
        var at = by[0];
        var path = new List<Vector2> { at };
        foreach (var to in by[1..])
        {
            var way = new WayRound();
            float yaw = 0;
            for (int i = 0; Vector2.Distance(at, to) > 0.1f; i++)
            {
                if (i > 6000) throw new InvalidOperationException($"stuck at {at - Jail.Building.Middle}, on the way to {to - Jail.Building.Middle}");
                StreetChases.Walk(ref at, ref yaw, way.Toward(at, to, Apart, Solid, (_, _) => false), 1, Apart, Solid, (_, _) => false);
                path.Add(at);
            }
        }
        return path;
    });

    /// <summary>Where somebody is who's come this far along it. Done if that's all of it.</summary>
    public static Vector2 Along(List<Vector2> path, float far, out bool done)
    {
        int i = (int)(far / Apart);
        done = i >= path.Count - 1;
        return path[Math.Min(i, path.Count - 1)];
    }

    public static float Long(List<Vector2> path) => (path.Count - 1) * Apart;

    public static List<Officer> Cops(DateTime now, StreetChases chases, JailRound.Noise noise = default) =>
        [JailRound.At(JailRound.Block, now, chases?.LateBy(JailRound.Block) ?? 0, noise), JailRound.At(JailRound.Hall, now, chases?.LateBy(JailRound.Hall) ?? 0, noise)];

    public static bool Notices(DateTime now, Vector2 at) => Cops(now, null).Any(c => JailRound.Notices(c, at));

    /// <summary>The nearest one who hears it and isn't after somebody, the way the server sends them.</summary>
    public static void Send(StreetChases chases, List<Officer> cops, Vector2 at, long who)
    {
        var free = cops.Where(c => JailRound.Hears(c, at) && !chases.Now.Any(n => n.Officer == c.Id)).ToList();
        if (free.Count > 0) chases.Send(free.MinBy(c => Vector2.Distance(new(c.X, c.Z), at)), who);
    }
}
